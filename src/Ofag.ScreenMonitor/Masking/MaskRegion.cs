namespace Ofag.ScreenMonitor.Masking;

/// <summary>
/// One rectangle of a captured frame that must be painted out, and the reason it was chosen.
/// The reason is carried through into the evidence so a reviewer can see that the mask came
/// from the control's own "this is a password field" flag, not from a list of known fields.
/// </summary>
public sealed class MaskRegion
{
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }

    /// <summary>Why this region was selected, e.g. "IsPassword=true".</summary>
    public string Reason { get; init; } = "";

    /// <summary>Accessible name of the control, for the evidence trail. Never the typed text.</summary>
    public string ElementName { get; init; } = "";

    /// <summary>UI Automation control type of the control, e.g. "ControlType.Edit".</summary>
    public string ControlType { get; init; } = "";

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public override string ToString() => $"[{X},{Y} {Width}x{Height}] {ControlType} '{ElementName}' ({Reason})";
}
