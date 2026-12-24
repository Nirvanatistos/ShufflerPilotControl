--[[
	ShufflerPilotControl Bridge Plugin for BizHawk Shuffler 2
	Runs inside authorblues/bizhawk-shuffler-2 to receive real-time effects
	and live shuffler commands from ShufflerPilotControl UI via atomic file queue.
--]]

local plugin = {}

plugin.name = "ShufflerPilotControl"
plugin.author = "ShufflerPilotControl"
plugin.settings = {
	{ name = 'ipc_dir', type = 'text', label = 'IPC Directory', default = 'ccp-ipc' },
	{ name = 'show_osd', type = 'boolean', label = 'Show OSD Alerts', default = true },
}

plugin.description = [[
Connects BizHawk + BizHawk Shuffler 2 to ShufflerPilotControl for TikTok Live
gift effects, universal emulator trolling, and live shuffler control.
]]

-- Minimal self-contained JSON decoder/encoder for Lua 5.1 / 5.4
local json = {}
do
	local function skip_ws(s, i)
		while i <= #s do
			local c = s:sub(i, i)
			if c == ' ' or c == '\t' or c == '\n' or c == '\r' then i = i + 1 else break end
		end
		return i
	end

	local parse_val

	local function parse_str(s, i)
		i = i + 1
		local out = {}
		while i <= #s do
			local c = s:sub(i, i)
			if c == '"' then
				return table.concat(out), i + 1
			elseif c == '\\' then
				local n = s:sub(i + 1, i + 1)
				if n == '"' or n == '\\' or n == '/' then table.insert(out, n); i = i + 2
				elseif n == 'b' then table.insert(out, '\b'); i = i + 2
				elseif n == 'f' then table.insert(out, '\f'); i = i + 2
				elseif n == 'n' then table.insert(out, '\n'); i = i + 2
				elseif n == 'r' then table.insert(out, '\r'); i = i + 2
				elseif n == 't' then table.insert(out, '\t'); i = i + 2
				elseif n == 'u' then
					local hex = tonumber(s:sub(i + 2, i + 5), 16) or 32
					table.insert(out, hex < 128 and string.char(hex) or '?')
					i = i + 6
				else
					table.insert(out, n); i = i + 2
				end
			else
				table.insert(out, c); i = i + 1
			end
		end
		return table.concat(out), i
	end

	local function parse_num(s, i)
		local num_str = s:match('^-?%d+%.?%d*[eE]?[+-]?%d*', i)
		return tonumber(num_str), i + #num_str
	end

	local function parse_arr(s, i)
		i = skip_ws(s, i + 1)
		local res = {}
		if s:sub(i, i) == ']' then return res, i + 1 end
		while i <= #s do
			local v
			v, i = parse_val(s, i)
			table.insert(res, v)
			i = skip_ws(s, i)
			local c = s:sub(i, i)
			if c == ']' then return res, i + 1 end
			i = skip_ws(s, i + 1)
		end
		return res, i
	end

	local function parse_obj(s, i)
		i = skip_ws(s, i + 1)
		local res = {}
		if s:sub(i, i) == '}' then return res, i + 1 end
		while i <= #s do
			local k, v
			k, i = parse_str(s, skip_ws(s, i))
			i = skip_ws(s, i)
			if s:sub(i, i) == ':' then i = i + 1 end
			v, i = parse_val(s, i)
			res[k] = v
			i = skip_ws(s, i)
			local c = s:sub(i, i)
			if c == '}' then return res, i + 1 end
			i = skip_ws(s, i + 1)
		end
		return res, i
	end

	parse_val = function(s, i)
		i = skip_ws(s, i)
		local c = s:sub(i, i)
		if c == '"' then return parse_str(s, i)
		elseif c == '{' then return parse_obj(s, i)
		elseif c == '[' then return parse_arr(s, i)
		elseif c == 't' then return true, i + 4
		elseif c == 'f' then return false, i + 5
		elseif c == 'n' then return nil, i + 4
		else return parse_num(s, i)
		end
	end

	function json.decode(s)
		if not s or s == '' then return nil end
		s = s:gsub('^\239\187\191', '')
		local ok, val = pcall(parse_val, s, 1)
		if ok then return val end
		return nil
	end

	local function esc_str(s)
		s = tostring(s):gsub('\\', '\\\\'):gsub('"', '\\"'):gsub('\n', '\\n'):gsub('\r', '\\r'):gsub('\t', '\\t')
		return '"' .. s .. '"'
	end

	function json.encode(v)
		local t = type(v)
		if t == 'nil' then return 'null'
		elseif t == 'boolean' then return v and 'true' or 'false'
		elseif t == 'number' then return (v ~= v or v == math.huge or v == -math.huge) and '0' or tostring(v)
		elseif t == 'string' then return esc_str(v)
		elseif t == 'table' then
			local is_arr = true
			local n = 0
			for k, _ in pairs(v) do
				n = n + 1
				if type(k) ~= 'number' or k < 1 or k > n or k % 1 ~= 0 then is_arr = false; break end
			end
			local parts = {}
			if is_arr then
				for i = 1, #v do table.insert(parts, json.encode(v[i])) end
				return '[' .. table.concat(parts, ',') .. ']'
			else
				for k, val in pairs(v) do
					table.insert(parts, esc_str(k) .. ':' .. json.encode(val))
				end
				return '{' .. table.concat(parts, ',') .. '}'
			end
		end
		return 'null'
	end
end

local ipc_dir = 'ccp-ipc'
local next_cmd_id = 1
local last_command_id = 0
local last_command_error = ''
local frame_counter = 0
local current_speed = 100
local speed_until
local pending_speeds = {}
local last_player_button = ''
local stream_paused = false
local command_detail = ''
local paused_until
local goal_key_down = false
local osd_alerts = {}
local timed_effects = {}
local audio_before_mute
local loading_game = false
local block_start_once = false
local frame_buttons = {}
local reward_overrides_applied = false
local rewind_states = {}
local rewind_target
local rewind_next_frame = 0
local rewind_sample_frame = 0
local rewind_supported = true
local checkpoint_slot_file = 'ccp-ipc/checkpoint.state'

local function countdown_second()
	if not ccp_options or stream_paused or not running or not next_swap_time then return 0 end
	local seconds = math.ceil((next_swap_time - config.frame_count) / 60)
	if seconds >= 1 and seconds <= 3 and #get_games_list() > 1 then return seconds end
	return 0
end

local function ensure_dirs()
	if make_dir then
		make_dir(ipc_dir)
		make_dir(ipc_dir .. '/inbox')
	end
end

local function add_osd(text, color, frames)
	table.insert(osd_alerts, {
		text = tostring(text or ''),
		color = color or 0xFF00E5FF,
		frames_left = frames or 180
	})
	if #osd_alerts > 5 then
		table.remove(osd_alerts, 1)
	end
end

local function write_status()
	if loading_game then return end
	local sys_id = is_rom_loaded() and emu.getsystemid() or 'NULL'
	local rom_name = is_rom_loaded() and gameinfo.getromname() or ''
	local rom_hash = is_rom_loaded() and gameinfo.getromhash() or ''
	local fc = (config and config.frame_count) or 0
	local cgf = (config and config.game_frame_count and config.current_game and config.game_frame_count[config.current_game]) or 0
	local rem_frames = math.ceil(math.max(0, (next_swap_time or 0) - fc))
	if next_swap_time == math.huge then rem_frames = -1 end

	local active_names = {}
	if speed_until then table.insert(active_names, string.format('Speed %d%%', current_speed)) end
	if rewind_target then table.insert(active_names, 'Rebobinando') end
	for _, eff in ipairs(timed_effects) do
		table.insert(active_names, eff.label or eff.kind)
	end

	local payload = json.encode({
		running = running == true,
		paused = client.ispaused(),
		system_id = sys_id,
		current_game = (config and config.current_game) or '',
		rom_name = rom_name,
		rom_hash = rom_hash,
		frame_count = fc,
		game_frame_count = cgf,
		remaining_swap_frames = rem_frames,
		min_swap = (config and config.min_swap) or 15,
		max_swap = (config and config.max_swap) or 45,
		auto_shuffle = (config and config.auto_shuffle) ~= false,
		total_swaps = (config and config.total_swaps) or 0,
		speed_percent = current_speed,
		completed_count = (config and config.completed_games and #config.completed_games) or 0,
		active_effects = active_names,
		last_command_id = last_command_id,
		last_command_error = last_command_error,
		last_player_button = last_player_button,
		session_paused = stream_paused,
		last_command_detail = command_detail,
		countdown_second = countdown_second(),
	})

	local tmp = ipc_dir .. '/status.tmp'
	local dst = ipc_dir .. '/status.json'
	local f = io.open(tmp, 'w')
	if f then
		f:write(payload)
		f:close()
		os.remove(dst)
		os.rename(tmp, dst)
	end
end

plugin.publish_status = write_status

function plugin.session_paused() return stream_paused end

function plugin.poll_save_request()
	local path = ipc_dir .. '/save-request.flag'
	local request = io.open(path, 'r')
	if not request then return end
	request:close()
	os.remove(path)
	local ok = save_current_game()
	local ack = io.open(ipc_dir .. '/save-reply.txt', 'w')
	if ack then ack:write(ok and 'ok' or 'error'); ack:close() end
end

function plugin.sync_session_pause()
	if loading_game then return end
	local marker = io.open(ipc_dir .. '/session-paused.flag', 'r')
	local requested = marker ~= nil
	if marker then marker:close() end
	if requested == stream_paused then return end
	stream_paused = requested
	if requested or paused_until then client.pause() else client.unpause() end
	write_status()
end

function plugin.apply_order(random)
	if random then
		config.shuffle_index = -1
	else
		config.shuffle_index = 0
		for index, name in ipairs(get_games_list()) do
			if name == config.current_game then config.shuffle_index = index; break end
		end
	end
end

local modifier_keys = {
	ctrl = { 'Ctrl', 'Control', 'LeftCtrl', 'RightCtrl', 'LeftControl', 'RightControl', 'LControl', 'RControl' },
	shift = { 'Shift', 'LeftShift', 'RightShift', 'LShift', 'RShift' },
	alt = { 'Alt', 'LeftAlt', 'RightAlt', 'LAlt', 'RAlt', 'LeftMenu', 'RightMenu' },
}

local function goal_pressed()
	if not ccp_options or ccp_options.shuffle_enabled == false then return false end
	local pressed = input.get()
	local normalized = {}
	for name, down in pairs(pressed) do if down then normalized[name:lower()] = true end end
	local hotkey = ccp_options.hotkey:lower():gsub('%s+', '')
	if normalized[hotkey] then return true end
	local found = false
	for key in hotkey:gmatch('[^+]+') do
		found = true
		if modifier_keys[key] then
			local down = false
			for _, name in ipairs(modifier_keys[key]) do
				if normalized[name:lower()] then down = true; break end
			end
			if not down then return false end
		elseif not normalized[key] then
			return false
		end
	end
	return found
end

local function set_speed(percent)
	-- BizHawk's speedmode uses the alternate speed while Ctrl is held.
	-- Set the active configuration directly. The run loop reads it every frame.
	local settings = client.getconfig()
	settings.ClockThrottle = true
	settings.VSyncThrottle = false
	settings.VSync = false
	settings.SoundThrottle = false
	settings.SuperHawkThrottle = false
	settings.Unthrottled = false
	settings.SpeedPercent = percent
	current_speed = percent
end

local function reapply_effects()
	if current_speed ~= 100 then set_speed(current_speed) end
	if audio_before_mute ~= nil then client.SetSoundOn(false) end
	if paused_until and not stream_paused then client.pause() end
end

function plugin.during_game_change(action, ...)
	if loading_game then return action(...) end
	local started = os.time()
	loading_game = true
	if paused_until and not stream_paused then client.unpause() end
	local result = table.pack(pcall(action, ...))
	loading_game = false
	local elapsed = math.max(0, os.time() - started)
	if speed_until then speed_until = speed_until + elapsed end
	if paused_until then paused_until = paused_until + elapsed end
	if is_rom_loaded() then reapply_effects() end
	write_status()
	if not result[1] then error(result[2], 0) end
	return table.unpack(result, 2, result.n)
end

local portable_actions = {
	set_speed = true, freeze_player = true, joypad_effect = true,
	audio_mute = true, pause_for = true, pause_toggle = true,
	force_swap = true, osd_alert = true, restart_current_game = true
}

local function clear_rewind_history()
	for _, state in ipairs(rewind_states) do memorysavestate.removestate(state.id) end
	rewind_states = {}
	rewind_target = nil
	rewind_sample_frame = is_rom_loaded() and emu.framecount() or 0
end

local function update_rewind()
	if rewind_target then
		if frame_counter >= rewind_next_frame then
			local state = table.remove(rewind_states)
			memorysavestate.loadcorestate(state.id)
			memorysavestate.removestate(state.id)
			if #rewind_states < rewind_target then
				rewind_target = nil
				rewind_sample_frame = emu.framecount()
				block_start_once = true
			else
				rewind_next_frame = frame_counter + 8
			end
		end
		return
	end
	local frame = emu.framecount()
	if not rewind_supported or frame - rewind_sample_frame < 60 then return end
	rewind_sample_frame = frame
	local ok, id = pcall(memorysavestate.savecorestate)
	if not ok or type(id) ~= 'string' or id == '' then
		rewind_supported = false
		return
	end
	table.insert(rewind_states, { id = id, frame = frame })
	if #rewind_states > 16 then memorysavestate.removestate(table.remove(rewind_states, 1).id) end
end

local function start_rewind(cmd)
	if not rewind_supported then error('El núcleo actual no admite rebobinado.', 0) end
	if rewind_target then error('Ya hay un rebobinado en curso.', 0) end
	local seconds = math.max(1, math.min(15, tonumber(cmd.durationSeconds) or 5))
	local frame = emu.framecount()
	local target = frame - seconds * 60
	local index = #rewind_states
	while index > 1 and rewind_states[index].frame > target do index = index - 1 end
	if index == 0 then error('Aún no hay historial para rebobinar. Juega unos segundos.', 0) end
	local state = rewind_states[index]
	command_detail = string.format('Retroceso de %.1f s', (frame - state.frame) / 60)
	if cmd.mode == 'playback' then
		rewind_target = index
		rewind_next_frame = frame_counter
	else
		memorysavestate.loadcorestate(state.id)
		while #rewind_states >= index do memorysavestate.removestate(table.remove(rewind_states).id) end
		rewind_sample_frame = emu.framecount()
	end
	block_start_once = true
end

local function handle_command(cmd)
	if type(cmd) ~= 'table' or not cmd.action then return end
	if cmd.rom_hash and not portable_actions[cmd.action] and (not is_rom_loaded() or gameinfo.getromhash() ~= cmd.rom_hash) then
		error('rom_changed', 0)
	end
	local act = cmd.action

	if act == 'set_speed' then
		if not is_rom_loaded() then error('No hay un juego cargado.', 0) end
		local pct = math.max(10, math.min(500, tonumber(cmd.percent) or 100))
		local dur = math.min(60, tonumber(cmd.durationSeconds) or 10)
		if pct == 100 then
			pending_speeds = {}
			speed_until = nil
			set_speed(100)
		elseif speed_until then
			table.insert(pending_speeds, {
				percent = pct, duration = math.max(1, math.ceil(dur)),
				banner = cmd.banner, color = tonumber(cmd.color)
			})
			command_detail = string.format('En cola · %d%%', pct)
			return
		else
			set_speed(pct)
			speed_until = os.time() + math.max(1, math.ceil(dur))
		end
		command_detail = string.format('%d%%', pct)
	elseif act == 'restart_current_game' then
		if not is_rom_loaded() then error('No hay un juego cargado.', 0) end
		-- Keep a recoverable state in the shuffler's usual backup rotation.
		save_current_game()
		clear_rewind_history()
		local hash = gameinfo.getromhash()
		plugin.during_game_change(client.reboot_core)
		if not is_rom_loaded() or gameinfo.getromhash() ~= hash then
			error('No se pudo reiniciar el juego actual.', 0)
		end
		frames_since_restart = 0
		rewind_supported = true
		block_start_once = true
		command_detail = 'Reinicio del juego actual'
	elseif act == 'rewind' then
		start_rewind(cmd)
	elseif act == 'freeze_player' then
		local dur = math.max(1, math.min(60, tonumber(cmd.durationSeconds) or 4))
		table.insert(timed_effects, {
			kind = 'joypad',
			label = cmd.label or 'Freeze Player',
			mode = 'disable_buttons',
			buttons = { 'Up', 'Down', 'Left', 'Right', 'A', 'B', 'X', 'Y', 'L', 'R', 'Start', 'Select', 'Z', 'C Up', 'C Down', 'C Left', 'C Right' },
			frames_left = math.floor(dur * 60)
		})
	elseif act == 'pause_toggle' then
		paused_until = nil
		client.togglepause()
	elseif act == 'pause_for' then
		paused_until = os.time() + math.max(1, math.min(60, tonumber(cmd.durationSeconds) or 3))
		client.pause()
	elseif act == 'force_swap' then
		block_start_once = true
		if cmd.target_game and cmd.target_game ~= '' and swap_game then
			swap_game(cmd.target_game)
		elseif swap_game_delay then
			swap_game_delay(1)
		end
	elseif act == 'mark_complete' then
		if not running or not config or cmd.target_game ~= config.current_game then error('rom_changed', 0) end
		if mark_complete then mark_complete() end
	elseif act == 'update_shuffler' then
		if config then
			if cmd.min_swap then config.min_swap = tonumber(cmd.min_swap) end
			if cmd.max_swap then config.max_swap = tonumber(cmd.max_swap) end
			if cmd.auto_shuffle ~= nil then config.auto_shuffle = cmd.auto_shuffle == true end
			if cmd.random_order ~= nil then plugin.apply_order(cmd.random_order) end
			if ccp_options then
				if cmd.hotkey then ccp_options.hotkey = cmd.hotkey end
				if cmd.countdown ~= nil then ccp_options.countdown = cmd.countdown end
				if cmd.shuffle_enabled ~= nil then ccp_options.shuffle_enabled = cmd.shuffle_enabled end
			end
			if cmd.output_files ~= nil then config.output_files = tonumber(cmd.output_files) end
			if save_config then save_config(config, 'shuffler-src/config.lua') end
			if update_next_swap_time then update_next_swap_time() end
		end
	elseif act == 'joypad_effect' then
		local dur = math.max(1, math.min(60, tonumber(cmd.durationSeconds) or 8))
		table.insert(timed_effects, {
			kind = 'joypad',
			label = cmd.label or ('Input: ' .. (cmd.mode or 'spam')),
			mode = cmd.mode or 'spam',
			buttons = cmd.buttons or { 'A', 'B' },
			frames_left = math.floor(dur * 60)
		})
	elseif act == 'audio_mute' then
		local dur = math.max(1, math.min(60, tonumber(cmd.durationSeconds) or 10))
		if audio_before_mute == nil then audio_before_mute = client.GetSoundOn() end
		client.SetSoundOn(false)
		table.insert(timed_effects, {
			kind = 'restore_audio',
			label = 'Muted',
			frames_left = math.floor(dur * 60)
		})
	elseif act == 'savestate_troll' then
		block_start_once = true
		local sub = cmd.mode or 'quick_load'
		if sub == 'save_checkpoint' then
			savestate.save(checkpoint_slot_file)
		elseif sub == 'load_checkpoint' then
			clear_rewind_history()
			savestate.load(checkpoint_slot_file)
		elseif sub == 'quick_save' then
			savestate.saveslot(1)
		elseif sub == 'quick_load' then
			clear_rewind_history()
			savestate.loadslot(1)
		end
	elseif act == 'osd_alert' then
		-- Banner already added above
	elseif act == 'input_corner' and ccp_options then
		ccp_options.input_corner = cmd.corner
	end
	if cmd.banner and cmd.banner ~= '' then
		add_osd(cmd.banner, tonumber(cmd.color) or 0xFF00E5FF, 210)
	end
end

local function process_inbox()
	local processed = false
	-- Check sequential command files (000001.json, 000002.json, ...)
	for _ = 1, 10 do
		local path = string.format('%s/inbox/%06d.json', ipc_dir, next_cmd_id)
		local f = io.open(path, 'r')
		if not f then break end
		local content = f:read('*all')
		f:close()
		os.remove(path)
		processed = true
		last_command_id = next_cmd_id
		last_command_error = ''
		command_detail = ''
		next_cmd_id = next_cmd_id + 1
		local cmd = json.decode(content)
		if cmd then
			local ok, err = pcall(handle_command, cmd)
			if not ok then
				last_command_error = tostring(err)
				log_message('ShufflerPilotControl command error: ' .. tostring(err), true)
			end
		else
			last_command_error = 'invalid_json'
			log_message('ShufflerPilotControl could not decode ' .. path, true)
		end
	end
	if processed then write_status() end
end

local function update_speed_timer()
	if not speed_until or os.time() < speed_until then return false end
	local next_speed = table.remove(pending_speeds, 1)
	set_speed(next_speed and next_speed.percent or 100)
	speed_until = next_speed and os.time() + next_speed.duration or nil
	if next_speed and next_speed.banner and next_speed.banner ~= '' then
		add_osd(next_speed.banner, next_speed.color, 210)
	end
	return true
end

local function adjust_swap_clock()
	-- Shuffler counts emulated frames. During speed effects count their
	-- equivalent at normal speed so turbo does not cut the effect short.
	if current_speed ~= 100 and next_swap_time and next_swap_time < math.huge then
		next_swap_time = next_swap_time + 1 - 100 / current_speed
	end
end

function plugin.poll_paused()
	if loading_game then return end
	plugin.poll_save_request()
	plugin.sync_session_pause()
	if stream_paused then return end
	process_inbox()
	local speed_reset = update_speed_timer()
	if paused_until and os.time() >= paused_until then
		paused_until = nil
		block_start_once = true
		client.unpause()
		write_status()
	elseif speed_reset then
		write_status()
	end
end

local n64_directions = {Up = 'DPad U', Down = 'DPad D', Left = 'DPad L', Right = 'DPad R'}

local function player_port(system)
	if system == 'GB' or system == 'GBC' or system == 'GB_GBC_SGB' or system == 'GBA' then
		-- Some handheld cores expose an unnumbered controller.
		if joypad.getwithmovie(1).A == nil then return nil end
	end
	return 1
end

function plugin.apply_reward_input()
	if not is_rom_loaded() then return end
	local blocked = block_start_once or speed_until ~= nil or paused_until ~= nil or rewind_target ~= nil or #timed_effects > 0
	if blocked then frame_buttons.Start = false end
	local overrides = next(frame_buttons) ~= nil
	if overrides or reward_overrides_applied then
		joypad.set(frame_buttons, player_port(emu.getsystemid()))
	end
	reward_overrides_applied = overrides
	block_start_once = false
	frame_buttons = {}
end

local function update_timed_effects()
	for i = #timed_effects, 1, -1 do
		local eff = timed_effects[i]
		eff.frames_left = eff.frames_left - 100 / current_speed

		if eff.kind == 'joypad' and is_rom_loaded() then
			local out = {}
			local system = emu.getsystemid()
			local port = player_port(system)
			local directions = system == 'N64' and n64_directions or nil
			local function button_name(name)
				return directions and directions[name] or name
			end
			if eff.mode == 'spam' then
				if (frame_counter % 6) < 3 then
					for _, b in ipairs(eff.buttons) do out[button_name(b)] = true end
				end
			elseif eff.mode == 'hold' then
				for _, b in ipairs(eff.buttons) do out[button_name(b)] = true end
			elseif eff.mode == 'invert_dpad' then
				local cur = joypad.getimmediate(port)
				local left, right = button_name('Left'), button_name('Right')
				local up, down = button_name('Up'), button_name('Down')
				out[left], out[right] = cur[right] == true, cur[left] == true
				out[up], out[down] = cur[down] == true, cur[up] == true
			elseif eff.mode == 'disable_buttons' then
				for _, b in ipairs(eff.buttons) do out[button_name(b)] = false end
			elseif eff.mode == 'random' then
				if (frame_counter % 8) == 0 then
					local pool = eff.buttons
					local pick = pool[math.random(#pool)]
					out[button_name(pick)] = true
				end
			end
			for button, pressed in pairs(out) do
				if frame_buttons[button] == nil then frame_buttons[button] = pressed end
			end
		end

		local expired = eff.frames_left <= 0
		if eff.kind == 'unpause' and eff.real_time_until and os.clock() >= eff.real_time_until then
			expired = true
		end

		if expired then
			block_start_once = true
			if eff.kind == 'unpause' then
				client.unpause()
			end
			table.remove(timed_effects, i)
		end
	end
	if audio_before_mute ~= nil then
		for _, eff in ipairs(timed_effects) do
			if eff.kind == 'restore_audio' then return end
		end
		client.SetSoundOn(audio_before_mute)
		audio_before_mute = nil
	end
end

-- Coordinates use a 144 x 68 canvas. Each button has its own hit indicator.
local controller_layouts = {
	NES = {
		shell = {{3,10},{141,10},{141,61},{3,61}},
		dpad = {27,38},
		buttons = {{'Select',55,45,17,7},{'Start',76,45,17,7},
			{'B',105,40,16,16,0xFFC94955},{'A',126,40,16,16,0xFFC94955}},
	},
	SNES = {
		shell = {{4,26},{11,15},{24,10},{120,10},{133,15},{140,26},{143,40},
			{138,54},{128,62},{112,65},{97,59},{47,59},{32,65},{16,62},{6,54},{1,40}},
		dpad = {27,38},
		buttons = {{'L',30,9,40,9},{'R',114,9,40,9},
			{'Select',61,45,15,6},{'Start',81,45,15,6},
			{'X',115,24,11,11,0xFFA991EE},{'Y',100,38,11,11,0xFFA991EE},
			{'A',130,38,11,11,0xFF775BC0},{'B',115,52,11,11,0xFF775BC0}},
	},
	GEN = {
		shell = {{3,36},{11,22},{28,14},{53,17},{72,21},{91,17},{116,14},
			{133,22},{141,36},{141,49},{132,62},{119,62},{97,50},{47,50},{25,62},{12,62},{3,49}},
		dpad = {28,35},
		buttons = {{'Start',70,32,15,7},{'Mode',116,12,23,7},
			{'X',88,31,9,9},{'Y',105,27,9,9},{'Z',122,25,9,9},
			{'A',92,47,12,12},{'B',109,43,12,12},{'C',126,39,12,12}},
	},
	N64 = {
		shell = {{4,15},{14,9},{44,9},{57,15},{88,15},{101,9},{130,9},
			{140,16},{143,38},{140,62},{132,66},{123,58},{112,42},{91,42},
			{82,65},{72,68},{62,65},{53,42},{32,42},{21,58},{12,66},{4,61},{1,37}},
		dpad = {26,28},
		buttons = {{'L',25,8,33,7},{'R',119,8,33,7},{'Start',72,25,10,10,0xFFD84C53},
			{'Z',72,61,16,7},{'A',105,40,11,11,0xFF6298E8},{'B',93,31,11,11,0xFF5EB291},
			{'C Up',123,16,8,8,0xFFC9A844},{'C Down',123,36,8,8,0xFFC9A844},
			{'C Left',113,26,8,8,0xFFC9A844},{'C Right',133,26,8,8,0xFFC9A844}},
		stick = {72,45},
	},
}

local handheld_shell = {{34,2},{110,2},{116,8},{116,56},{106,66},{34,66},{28,60},{28,8}}
local handheld_buttons = {{'Select',56,56,14,6},{'Start',76,56,14,6},
	{'A',101,32,12,12,0xFFC94955},{'B',88,43,12,12,0xFFC94955}}
local handheld = {shell = handheld_shell, dpad = {48,35}, buttons = handheld_buttons}
controller_layouts.GB = handheld
controller_layouts.GBC = handheld
controller_layouts.GB_GBC_SGB = handheld
controller_layouts.GBA = {
	shell = {{3,19},{16,10},{128,10},{141,19},{143,44},{135,57},{114,64},{30,64},{9,57},{1,44}},
	dpad = {24,36},
	buttons = {{'L',24,9,30,7},{'R',120,9,30,7},{'Select',61,54,14,6},{'Start',82,54,14,6},
		{'A',125,31,13,13,0xFF6593CC},{'B',108,42,13,13,0xFF6593CC}},
}

local standard_dpad = {'Up','Down','Left','Right'}
local dpad_offsets = {{0,-9},{0,9},{-9,0},{9,0}}
local control_edge, control_active = 0xFFB1BED0, 0xFF61E9FF

local function draw_controller(corner, top)
	if not is_rom_loaded() then return end
	local system = emu.getsystemid()
	local layout = controller_layouts[system]
	if not layout then return end
	local width, height = client.screenwidth(), client.screenheight()
	local zoom = math.min(1.15, (width - 16) / 144, (height - top - 8) / 68)
	if zoom < 0.5 then return end
	local function scale(value) return math.floor(value * zoom + 0.5) end
	local x = corner:find('right', 1, true) and width - scale(144) - 8 or 8
	local y = corner:find('bottom', 1, true) and height - scale(68) - 8 or top
	local keys = joypad.getwithmovie(player_port(system))
	local function shape(cx, cy, w, h, fill, round)
		local left, top_edge = x + scale(cx - w / 2), y + scale(cy - h / 2)
		if round then
			gui.drawEllipse(left, top_edge, scale(w), scale(h), control_edge, fill)
		else
			gui.drawBox(left, top_edge, left + scale(w), top_edge + scale(h), control_edge, fill)
		end
	end
	local outline = {}
	for i, point in ipairs(layout.shell) do
		outline[i] = {scale(point[1]), scale(point[2])}
	end
	gui.drawPolygon(outline, x, y, control_edge, 0xDD202938)
	local dpad = layout.dpad
	shape(dpad[1], dpad[2], 18, 18, 0xFF465266, true)
	for i, direction in ipairs(standard_dpad) do
		local name = system == 'N64' and n64_directions[direction] or direction
		local offset = dpad_offsets[i]
		shape(dpad[1] + offset[1], dpad[2] + offset[2], 10, 10,
			keys[name] == true and control_active or 0xFF465266, false)
	end
	for _, button in ipairs(layout.buttons) do
		local name, cx, cy, w, h, color = table.unpack(button)
		-- Three-button Genesis mode has no X, Y, Z or Mode.
		if keys[name] ~= nil or system ~= 'GEN' then
			local active = keys[name] == true
			shape(cx, cy, w, h, active and control_active or color or 0xFF465266, w == h)
			local label = name == 'Select' and 'SEL' or name == 'Start' and 'ST'
				or name:match('^C ') and 'C' or name
			if zoom >= 0.85 and (w >= 10 or name:match('^C ')) then
				gui.drawText(x + scale(cx), y + scale(cy - 5), label,
					active and 0xFF10202A or 0xFFFFFFFF, 0x00000000, 7, 'Segoe UI', 'bold', 'center')
			end
		end
	end
	if layout.stick then
		local sx, sy = layout.stick[1], layout.stick[2]
		local ax, ay = tonumber(keys['X Axis']) or 0, tonumber(keys['Y Axis']) or 0
		local function offset(axis) return math.max(-5, math.min(5, axis / 25)) end
		shape(sx, sy, 20, 20, 0xFF465266, true)
		shape(sx + offset(ax), sy - offset(ay), 9, 9,
			(ax ~= 0 or ay ~= 0) and control_active or 0xFF8996AA, true)
	end
end

local function draw_osd(settings)
	local show_alerts = not settings or settings.show_osd ~= false
	local seconds = countdown_second()
	local show_countdown = seconds > 0 and ccp_options.countdown
	local corner = ccp_options and ccp_options.input_corner
	local show_input = corner and corner ~= ''
	if not show_countdown and not show_input and (not show_alerts or #osd_alerts == 0) then return end
	gui.use_surface('client')
	local y = 8
	if show_countdown then
		gui.drawText(14, y, string.format('Cambio de juego en %d...', seconds), 0xFFFFFFFF, 0xDD111827, 14, 'Segoe UI', 'bold')
		y = y + 25
	end
	local controller_top = y
	if show_alerts and (corner == 'top-left' or (corner == 'top-right' and client.screenwidth() < 540)) then
		controller_top = y + #osd_alerts * 24
	end
	if show_input then draw_controller(corner, controller_top) end
	if not show_alerts then return end
	for i = #osd_alerts, 1, -1 do
		local a = osd_alerts[i]
		gui.drawBox(8, y, 360, y + 20, 0xCC111827, 0xCC111827)
		gui.drawText(14, y + 3, a.text, a.color, 0x00000000, 12, 'Segoe UI', 'bold')
		y = y + 24
		a.frames_left = a.frames_left - 1
		if a.frames_left <= 0 then
			table.remove(osd_alerts, i)
		end
	end
end

function plugin.on_setup(data, settings)
	if ccp_options and ccp_options.session and ccp_options.session ~= '' then
		checkpoint_slot_file = ccp_options.session .. '/checkpoint.state'
	end
	if settings and settings.ipc_dir and settings.ipc_dir ~= '' then
		ipc_dir = settings.ipc_dir
	end
	ensure_dirs()
	-- Sync next_cmd_id to 1 on fresh startup
	next_cmd_id = 1
	write_status()
end

function plugin.on_game_load(data, settings)
	clear_rewind_history()
	rewind_supported = true
	last_player_button = ''
	goal_key_down = goal_pressed()
	ensure_dirs()
	if not loading_game then reapply_effects() end
	write_status()
end

function plugin.on_frame(data, settings)
	if loading_game then return end
	frame_counter = frame_counter + 1
	local ok, buttons = pcall(joypad.getimmediate, player_port(emu.getsystemid()))
	if ok and type(buttons) == 'table' then
		for button, pressed in pairs(buttons) do
			if pressed == true then last_player_button = tostring(button); break end
		end
	end
	plugin.sync_session_pause()
	if stream_paused then return end
	process_inbox()
	if client.ispaused() then return end
	update_speed_timer()
	update_rewind()
	if rewind_target then
		if next_swap_time and next_swap_time < math.huge then next_swap_time = next_swap_time + 1 end
	else
		adjust_swap_clock()
	end
	local goal = goal_pressed()
	if goal and not goal_key_down and running and frames_since_restart > 15 then
		goal_key_down = true
		mark_complete()
		return
	end
	goal_key_down = goal
	update_timed_effects()
	draw_osd(settings)

	if (frame_counter % 15) == 0 then
		write_status()
	end
end

function plugin.on_game_save(data, settings)
	write_status()
end

function plugin.on_complete(data, settings)
	write_status()
end

return plugin
