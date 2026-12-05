namespace Folio.UI.Services;

/// <summary>
/// The interface is drawn at <see cref="Base"/> of its design size, so the whole window (text, icons, covers) is compact by
/// default. The "Interface text size" setting multiplies it. To make Folio larger or smaller overall, change <see cref="Base"/>
/// rather than individual sizes.
/// </summary>
public static class UiScale
{
    public const double Base = 0.85;

    public static double Effective(double fontScale) => fontScale * Base;
}
