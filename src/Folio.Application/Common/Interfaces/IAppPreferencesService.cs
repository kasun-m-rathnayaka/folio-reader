namespace Folio.Application.Common.Interfaces;

/// <summary>Motion setting (SET-1). <see cref="System"/> follows the operating system's reduced-motion preference.</summary>
public enum MotionPreference { System, Full, Reduced, Off }

public record AppPreferences(bool DarkMode = true, bool GridView = true, bool SidebarCollapsed = false,
    double FontScale = 1, MotionPreference Motion = MotionPreference.System,
    DateTimeOffset? BackupReminderAt = null);

public interface IAppPreferencesService
{
    AppPreferences Current { get; }
    void Save(AppPreferences preferences);
}
