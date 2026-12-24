--[[
	ShufflerPilotControl Boot Wrapper for authorblues/bizhawk-shuffler-2
	Allows ShufflerPilotControl UI to start shuffler.lua directly using the
	generated shuffler-src/config.lua without popping up the redundant WinForms
	setup dialog, while preserving 100% of authorblues' original shuffler logic.
--]]

local function probe_games()
	local file = assert(io.open('ccp-ipc/probe.tsv', 'w'))
	for name in io.lines('ccp-ipc/games.txt') do
		local ok, result = pcall(client.openrom, 'games/' .. name)
		local system = ok and result ~= false and emu.getsystemid() or 'NULL'
		if system ~= 'NULL' then
			for _ = 1, 8 do emu.frameadvance() end
			client.closerom()
		end
		file:write(system, '\n')
		file:flush()
		emu.yield()
	end
	file:close()
end

do
	package.preload['shuffler-src.setupform'] = function()
		return {
			initial_setup = function(callback)
				-- The launcher prepares the ROM list and save folder using .NET,
				-- so the shuffler doesn't have to open a command prompt.
				local original_get_dir_contents = get_dir_contents
				get_dir_contents = function(dir, tmp, force)
					if dir ~= GAMES_FOLDER then return original_get_dir_contents(dir, tmp, force) end
					local games = {}
					for name in io.lines('ccp-ipc/games.txt') do
						games[#games + 1] = name
					end
					return games
				end
				delete_savestates = function() end
				ccp_options = dofile('ccp-ipc/session-options.lua')
				if ccp_options.session and ccp_options.session ~= '' then
					config = {}
					load_config(ccp_options.session .. '/config.lua')
					STATES_FOLDER = ccp_options.session .. '/states'
					local original_save = save_config
					save_config = function(data, path)
						if path == 'shuffler-src/config.lua' then path = ccp_options.session .. '/config.lua' end
						return original_save(data, path)
					end
				end
				config.auto_shuffle = ccp_options.auto_shuffle
				config.min_swap = ccp_options.min_swap
				config.max_swap = ccp_options.max_swap
				config.output_files = ccp_options.output_files
				config.hk_complete = '' -- The bridge handles modifier combinations and key edges.
				local first = io.open('ccp-ipc/first-game.txt', 'r')
				if first then
					config.current_game = first:read('*l')
					first:close()
				end
				if config.current_game then
					local listed = false
					for _, name in ipairs(get_games_list()) do
						if name == config.current_game then listed = true; break end
					end
					if not listed then config.current_game = nil end
				end
				config.plugins = config.plugins or {}
				config.plugins.countdown = nil -- The bridge displays and configures the countdown.
				config.plugins.shufflerpilotcontrol = config.plugins.shufflerpilotcontrol or { state = {}, settings = {} }
				for pname in pairs(config.plugins) do
					local pmod = require(PLUGINS_FOLDER .. '.' .. pname)
					pmod._module = pname
					local entry = config.plugins[pname]
					entry.settings = entry.settings or {}
					entry.state = entry.state or {}
					for _, setting in ipairs(pmod.settings or {}) do
						if entry.settings[setting.name] == nil then
							entry.settings[setting.name] = setting.default
						end
					end
				end
				local bridge = require(PLUGINS_FOLDER .. '.shufflerpilotcontrol')
				local last_saved_game, last_saved_frame
				save_current_game = function()
					if not config.current_game or not is_rom_loaded() then return true end
					if last_saved_game == config.current_game and last_saved_frame == config.frame_count then return true end
					local path = get_savestate_file()
					local pending = path .. '.pending'
					os.remove(pending)
					local ok, saved = pcall(savestate.save, pending, true)
					if not ok or saved == false or not file_exists(pending) then
						log_message('No se pudo guardar el estado de ' .. config.current_game)
						return false
					end
					if file_exists(path) then
						for index = STATES_BACKUPS, 2, -1 do
							local older, newer = path .. '.bk' .. index, path .. '.bk' .. (index - 1)
							os.remove(older)
							os.rename(newer, older)
						end
						os.remove(path .. '.bk1')
						if not os.rename(path, path .. '.bk1') then return false end
					end
					if not os.rename(pending, path) then
						os.rename(path .. '.bk1', path)
						return false
					end
					last_saved_game, last_saved_frame = config.current_game, config.frame_count
					return true
				end
				local load = load_game
				load_game = function(...)
					return bridge.during_game_change(load, ...)
				end
				local swap = swap_game
				swap_game = function(...)
					if bridge.session_paused() then return false end
					return bridge.during_game_change(swap, ...)
				end
				bridge.apply_order(ccp_options.random_order)
				local complete = mark_complete
				mark_complete = function()
					if #get_games_list() == 1 then save_current_game() end
					complete()
					bridge.publish_status()
				end
				local frameadvance = emu.frameadvance
				emu.frameadvance = function()
					bridge.poll_save_request()
					bridge.sync_session_pause()
					while client.ispaused() do
						emu.yield()
						bridge.poll_paused()
					end
					bridge.apply_reward_input()
					frameadvance()
				end
				if callback then callback() end
			end,
			update_plugin_label = function() end
		}
	end
end

local probe = io.open('ccp-ipc/probe.flag', 'r')
local ok, err = xpcall(function()
	if probe then probe:close(); probe_games() else dofile('shuffler.lua') end
end, debug.traceback)
if not ok then
	local log = io.open('ccp-ipc/error.log', 'w')
	if log then log:write(err); log:close() end
	error(err)
end
