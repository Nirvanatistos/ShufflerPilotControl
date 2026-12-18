namespace ShufflerPilotControl.Services;

public static class Localization
{
    private static readonly Dictionary<string, (string Es, string En)> Strings = new()
    {
        ["AppTitle"] = ("ShufflerPilotControl", "ShufflerPilotControl"),
        ["TabLive"] = ("🔴 En Vivo y Control", "🔴 Live & Control"),
        ["TabShuffler"] = ("🔀 Shuffler (authorblues)", "🔀 Shuffler (authorblues)"),
        ["TabGifts"] = ("🎁 Regalos y Efectos", "🎁 Gifts & Effects"),
        ["TabSimulator"] = ("🧪 Simulador", "🧪 Simulator"),
        ["TabSettings"] = ("⚙️ Ajustes y Versiones", "⚙️ Settings & Versions"),

        ["BtnStartBizHawk"] = ("▶ Iniciar Emulador + Shuffler", "▶ Launch Emulator + Shuffler"),
        ["BtnStopBizHawk"] = ("⏹ Detener Emulador", "⏹ Stop Emulator"),
        ["BtnClassicSetup"] = ("🛠 Setup Clásico authorblues", "🛠 Classic authorblues Setup"),
        ["BtnDock"] = ("📐 Acoplar con BizHawk", "📐 Dock with BizHawk"),
        ["BtnToggleChat"] = ("💬 Chat", "💬 Chat"),
        ["BtnToggleConfig"] = ("⚙️ Panel", "⚙️ Panel"),
        ["BtnConnectTikTok"] = ("Conectar TikTok", "Connect TikTok"),
        ["BtnDisconnectTikTok"] = ("Desconectar", "Disconnect"),

        ["StatusBizHawkOff"] = ("BizHawk: Detenido", "BizHawk: Stopped"),
        ["StatusBizHawkOn"] = ("BizHawk: Activo", "BizHawk: Running"),
        ["StatusTikTokOff"] = ("TikTok: Desconectado", "TikTok: Disconnected"),
        ["StatusTikTokConnecting"] = ("TikTok: Conectando...", "TikTok: Connecting..."),
        ["StatusTikTokOn"] = ("TikTok: En Vivo", "TikTok: Live"),

        ["LblCurrentGame"] = ("Juego actual:", "Current game:"),
        ["LblNextSwap"] = ("Próximo cambio:", "Next swap:"),
        ["LblTotalSwaps"] = ("Cambios totales:", "Total swaps:"),
        ["LblSpeed"] = ("Velocidad:", "Speed:"),
        ["BtnForceSwap"] = ("🔀 Cambiar Juego Ahora", "🔀 Force Swap Now"),
        ["BtnPause"] = ("⏸ Pausar / Reanudar", "⏸ Pause / Resume"),
        ["BtnResetSpeed"] = ("⚡ Velocidad 100%", "⚡ Reset Speed 100%"),
        ["BtnMarkComplete"] = ("✅ Marcar Completado", "✅ Mark Completed"),

        ["LblRomsFolder"] = ("Carpeta de ROMs:", "ROMs Folder:"),
        ["BtnOpenRoms"] = ("📂 Abrir Carpeta", "📂 Open Folder"),
        ["BtnAddRoms"] = ("➕ Agregar ROMs", "➕ Add ROMs"),
        ["BtnRefreshRoms"] = ("🔄 Re-escanear", "🔄 Rescan"),
        ["BtnApplyLive"] = ("💾 Guardar y Aplicar en Vivo", "💾 Save & Apply Live"),
        ["BtnResetStates"] = ("🗑 Borrar Savestates", "🗑 Clear Savestates"),

        ["LblGiftsHeader"] = ("Configura qué ocurre en el juego cuando un viewer dona en TikTok:", "Configure what happens in-game when a viewer sends a TikTok gift:"),
        ["BtnAddRule"] = ("➕ Agregar Regla", "➕ Add Rule"),
        ["BtnLoadPresets"] = ("✨ Cargar Presets Recomendados", "✨ Load Recommended Presets"),
        ["BtnDeleteRule"] = ("🗑 Quitar", "🗑 Remove"),

        ["LblSimHeader"] = ("Prueba regalos, rachas, chat y efectos sin necesidad de estar en directo:", "Test gifts, combos, chat, and effects offline without going live:"),
        ["BtnSendSimGift"] = ("🎁 Simular Regalo", "🎁 Simulate Gift"),
        ["BtnSendSimChat"] = ("💬 Simular Chat", "💬 Simulate Chat"),

        ["LblUpdates"] = ("Actualizaciones y Downgrade Automático (GitHub)", "Auto-Updates & Automatic Downgrade (GitHub)"),
        ["BtnCheckUpdates"] = ("🔄 Buscar Actualizaciones", "🔄 Check for Updates"),
        ["BtnSyncCatalog"] = ("📦 Actualizar Catálogo de Juegos", "📦 Update Game Catalog"),
        ["BtnUpdateNow"] = ("⬇ Actualizar e Instalar Ahora", "⬇ Update & Install Now"),
        ["BtnDowngrade"] = ("⏪ Instalar Versión Seleccionada (Downgrade)", "⏪ Install Selected Version (Downgrade)"),
        ["LblLanguage"] = ("Idioma / Language:", "Language / Idioma:"),
        ["LblChatHeader"] = ("💬 Chat y Alertas de TikTok", "💬 TikTok Chat & Alerts"),
        ["NoRomsHint"] = ("Agrega tus archivos ROM (.smc, .sfc, .nes, .z64, .bin/.cue, etc.) para comenzar.", "Add your ROM files (.smc, .sfc, .nes, .z64, .bin/.cue, etc.) to get started.")
    };

    public static string T(string key, string lang)
    {
        if (Strings.TryGetValue(key, out var pair))
            return lang == "en" ? pair.En : pair.Es;
        return key;
    }
}
