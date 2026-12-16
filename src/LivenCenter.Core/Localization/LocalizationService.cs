using System.ComponentModel;

namespace LivenCenter.Core.Localization;

public sealed class LocalizationService : INotifyPropertyChanged
{
    private static readonly Dictionary<string, string> Ru = new()
    {
        ["Home"] = "Главная",
        ["ModulesTitle"] = "Модули",
        ["ModulesSubtitle"] = "Управляйте инструментами и обновлениями из одного места",
        ["Settings"] = "Настройки",
        ["Menu"] = "Меню",
        ["SearchModules"] = "Поиск модулей...",
        ["FilterAll"] = "Все",
        ["FilterInstalled"] = "Установленные",
        ["FilterUpdates"] = "Обновления",
        ["Open"] = "Открыть",
        ["Install"] = "Установить",
        ["Installing"] = "Проверка SHA-256...",
        ["Update"] = "Обновить",
        ["Installed"] = "Установлен",
        ["Disabled"] = "Выключен",
        ["UpdateReady"] = "Обновление",
        ["ModuleInfo"] = "О модуле",
        ["ModuleSettings"] = "Настройки модуля",
        ["DeleteModule"] = "Удалить",
        ["DeleteModuleConfirm"] = "Удалить модуль и его локальные данные?",
        ["ConfirmDelete"] = "Да, удалить",
        ["Cancel"] = "Отмена",
        ["CheckingModuleUpdates"] = "Проверка обновлений...",
        ["UpdatingModule"] = "Обновление модуля...",
        ["UninstallingModule"] = "Удаление модуля...",
        ["ModuleUpToDate"] = "Установлена последняя версия",
        ["ModuleUpdatedTo"] = "Обновлено до",
        ["ModuleDisabledHint"] = "Модуль выключен. Включите его, чтобы изменить внутренние настройки, или обновите / удалите ниже.",
        ["RestartRequired"] = "Требуется перезапустить приложение",
        ["RestartNow"] = "Перезапустить",
        ["Permissions"] = "Разрешения",
        ["Source"] = "Источник",
        ["Version"] = "Версия",
        ["Close"] = "Закрыть",
        ["NoModulesFound"] = "Модули не найдены",
        ["CheckUpdates"] = "Проверить обновления",
        ["RegistryVerified"] = "Подпись Ed25519 подтверждена",
        ["RegistryOffline"] = "Локальный режим",

        // Settings
        ["Appearance"] = "Оформление",
        ["ThemeLabel"] = "Тема интерфейса",
        ["ThemeSystem"] = "Системная",
        ["ThemeLight"] = "Светлая",
        ["ThemeDark"] = "Тёмная",
        ["ThemeLiquidGlass"] = "Liquid Glass",
        ["AccentLabel"] = "Цветовой акцент",
        ["AccentIntensityLabel"] = "Интенсивность цвета",
        ["AccentIntensityCalm"] = "Спокойный",
        ["AccentIntensityVivid"] = "Яркий",
        ["GlassSectionLabel"] = "Параметры Liquid Glass",
        ["GlassToneLabel"] = "Оттенок стекла",
        ["GlassToneLight"] = "Светлое",
        ["GlassToneDark"] = "Тёмное",
        ["GlassDensityLabel"] = "Плотность стекла",
        ["GlassDensityClear"] = "Прозрачное",
        ["GlassDensityFrosted"] = "Матовое",
        ["LanguageSection"] = "Язык",
        ["LanguageLabel"] = "Язык интерфейса",
        ["NetworkSection"] = "Прокси для модулей",
        ["ProxyProtocol"] = "Протокол",
        ["ProxyOff"] = "Выкл",
        ["ProxyHost"] = "Адрес сервера",
        ["ProxyPort"] = "Порт",
        ["ProxyUser"] = "Логин (необязательно)",
        ["ProxyPass"] = "Пароль (шифруется DPAPI)",
        ["TestProxy"] = "Проверить",
        ["SaveProxy"] = "Применить",
        ["ProxySaved"] = "Сохранено",
        ["ProxyTesting"] = "Проверка...",
        ["ProxyOk"] = "Соединение активно",
        ["ProxyFail"] = "Не удалось подключиться",
        ["BehaviorSection"] = "Приложение",
        ["TrayLabel"] = "Сворачивать в трей при закрытии",
        ["TrayHint"] = "Полный выход — через меню иконки в трее",
        ["TrayOpen"] = "Открыть LivenCenter",
        ["TrayExit"] = "Выход",
        ["AboutSection"] = "О приложении",
        ["CurrentVersion"] = "Актуальная версия",
        ["CheckAppUpdates"] = "Проверить обновления",
        ["CheckingUpdates"] = "Проверка...",
        ["AppUpToDate"] = "Установлена последняя версия",
        ["CoreUpdateAvailable"] = "Доступно обновление LivenCenter",
        ["ModuleUpdatesAvailable"] = "Доступны обновления модулей",
        ["DownloadUpdate"] = "Скачать",
        ["ViewUpdates"] = "Посмотреть",
        ["CommunityLinks"] = "Сообщество и исходный код",
        ["StorageMode"] = "Режим хранения",
        ["ModePortable"] = "Portable (рядом с exe)",
        ["ModeAppData"] = "AppData (защищённый)"
    };

    private static readonly Dictionary<string, string> En = new()
    {
        ["Home"] = "Home",
        ["ModulesTitle"] = "Modules",
        ["ModulesSubtitle"] = "Manage your utilities and updates from one workspace",
        ["Settings"] = "Settings",
        ["Menu"] = "Menu",
        ["SearchModules"] = "Search modules...",
        ["FilterAll"] = "All",
        ["FilterInstalled"] = "Installed",
        ["FilterUpdates"] = "Updates",
        ["Open"] = "Open",
        ["Install"] = "Install",
        ["Installing"] = "Verifying SHA-256...",
        ["Update"] = "Update",
        ["Installed"] = "Installed",
        ["Disabled"] = "Disabled",
        ["UpdateReady"] = "Update",
        ["ModuleInfo"] = "Module Info",
        ["ModuleSettings"] = "Module settings",
        ["DeleteModule"] = "Uninstall",
        ["DeleteModuleConfirm"] = "Uninstall this module and its local data?",
        ["ConfirmDelete"] = "Yes, uninstall",
        ["Cancel"] = "Cancel",
        ["CheckingModuleUpdates"] = "Checking for updates...",
        ["UpdatingModule"] = "Updating module...",
        ["UninstallingModule"] = "Uninstalling...",
        ["ModuleUpToDate"] = "Already up to date",
        ["ModuleUpdatedTo"] = "Updated to",
        ["ModuleDisabledHint"] = "Module is disabled. Enable it to configure internal settings, or update / uninstall below.",
        ["RestartRequired"] = "Restart required to apply language",
        ["RestartNow"] = "Restart",
        ["Permissions"] = "Permissions",
        ["Source"] = "Source",
        ["Version"] = "Version",
        ["Close"] = "Close",
        ["NoModulesFound"] = "No modules found",
        ["CheckUpdates"] = "Refresh",
        ["RegistryVerified"] = "Ed25519 verified",
        ["RegistryOffline"] = "Local mode",

        // Settings
        ["Appearance"] = "Appearance",
        ["ThemeLabel"] = "Theme",
        ["ThemeSystem"] = "System",
        ["ThemeLight"] = "Light",
        ["ThemeDark"] = "Dark",
        ["ThemeLiquidGlass"] = "Liquid Glass",
        ["AccentLabel"] = "Color accent",
        ["AccentIntensityLabel"] = "Color intensity",
        ["AccentIntensityCalm"] = "Calm",
        ["AccentIntensityVivid"] = "Vivid",
        ["GlassSectionLabel"] = "Liquid Glass settings",
        ["GlassToneLabel"] = "Glass tone",
        ["GlassToneLight"] = "Light",
        ["GlassToneDark"] = "Dark",
        ["GlassDensityLabel"] = "Glass density",
        ["GlassDensityClear"] = "Clear",
        ["GlassDensityFrosted"] = "Frosted",
        ["LanguageSection"] = "Language",
        ["LanguageLabel"] = "Interface language",
        ["NetworkSection"] = "Module Proxy",
        ["ProxyProtocol"] = "Protocol",
        ["ProxyOff"] = "Off",
        ["ProxyHost"] = "Host",
        ["ProxyPort"] = "Port",
        ["ProxyUser"] = "Username (optional)",
        ["ProxyPass"] = "Password (DPAPI encrypted)",
        ["TestProxy"] = "Test",
        ["SaveProxy"] = "Apply",
        ["ProxySaved"] = "Saved",
        ["ProxyTesting"] = "Testing...",
        ["ProxyOk"] = "Connected",
        ["ProxyFail"] = "Connection failed",
        ["BehaviorSection"] = "Application",
        ["TrayLabel"] = "Minimize to tray on close",
        ["TrayHint"] = "Right-click tray icon to exit completely",
        ["TrayOpen"] = "Open LivenCenter",
        ["TrayExit"] = "Exit",
        ["AboutSection"] = "About",
        ["CurrentVersion"] = "Version",
        ["CheckAppUpdates"] = "Check for updates",
        ["CheckingUpdates"] = "Checking...",
        ["AppUpToDate"] = "Up to date",
        ["CoreUpdateAvailable"] = "LivenCenter update available",
        ["ModuleUpdatesAvailable"] = "Module updates available",
        ["DownloadUpdate"] = "Download",
        ["ViewUpdates"] = "View",
        ["CommunityLinks"] = "Community & source",
        ["StorageMode"] = "Storage mode",
        ["ModePortable"] = "Portable (next to exe)",
        ["ModeAppData"] = "AppData (protected)"
    };

    private string _language = "ru";

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<string>? LanguageChanged;

    public string CurrentLanguage => _language;

    public LocalizationService(string initialLanguage = "ru")
    {
        _language = Normalize(initialLanguage);
    }

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        var dict = _language == "en" ? En : Ru;
        return dict.TryGetValue(key, out var val) ? val : key;
    }

    public void SetLanguage(string language)
    {
        var norm = Normalize(language);
        if (_language == norm)
            return;

        _language = norm;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        LanguageChanged?.Invoke(this, _language);
    }

    private static string Normalize(string? lang)
        => string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
}
