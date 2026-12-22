using System.Windows.Automation;

namespace Ofag.ScreenMonitor.Masking;

/// <summary>
/// Finds the password fields in a window by asking Windows what each control is.
/// A control is masked because UI Automation reports IsPassword = true for it, which is a
/// property of the control itself. No list of field names is consulted, so a password box
/// that is added to the program tomorrow is masked the first time it is shown.
/// </summary>
public static class PasswordFieldScanner
{
    public static PasswordScanResult Scan(IntPtr windowHandle, int frameOriginX, int frameOriginY, int frameWidth, int frameHeight)
    {
        var result = new PasswordScanResult { PropertyUsed = "UIAutomation IsPasswordProperty" };
        AutomationElement root;
        try { root = AutomationElement.FromHandle(windowHandle); }
        catch (Exception ex)
        {
            result.Error = "could not attach to the window's accessibility tree: " + ex.GetType().Name + ": " + ex.Message;
            return result;
        }

        AutomationElementCollection all;
        try { all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition); }
        catch (Exception ex)
        {
            result.Error = "accessibility tree walk failed: " + ex.GetType().Name + ": " + ex.Message;
            return result;
        }

        result.ElementsInspected = all.Count;
        foreach (AutomationElement element in all)
        {
            AutomationElement.AutomationElementInformation info;
            try { info = element.Current; }
            catch { continue; }

            if (!info.IsPassword) continue;

            var bounds = info.BoundingRectangle;
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
            {
                result.SkippedWithoutBounds++;
                continue;
            }

            // Screen pixels -> frame pixels, clipped to the captured frame.
            var x = (int)Math.Round(bounds.X) - frameOriginX;
            var y = (int)Math.Round(bounds.Y) - frameOriginY;
            var w = (int)Math.Round(bounds.Width);
            var h = (int)Math.Round(bounds.Height);

            var clippedX = Math.Max(0, x);
            var clippedY = Math.Max(0, y);
            var clippedRight = Math.Min(frameWidth, x + w);
            var clippedBottom = Math.Min(frameHeight, y + h);
            if (clippedRight <= clippedX || clippedBottom <= clippedY)
            {
                result.SkippedOutsideFrame++;
                continue;
            }

            result.Regions.Add(new MaskRegion
            {
                X = clippedX,
                Y = clippedY,
                Width = clippedRight - clippedX,
                Height = clippedBottom - clippedY,
                Reason = "IsPassword=true",
                ElementName = SafeName(info.Name),
                ControlType = SafeControlType(info.ControlType)
            });
        }

        return result;
    }

    private static string SafeName(string? name) => string.IsNullOrWhiteSpace(name) ? "(unnamed)" : name!;

    private static string SafeControlType(ControlType? type) => type?.ProgrammaticName ?? "(unknown)";
}

public sealed class PasswordScanResult
{
    public List<MaskRegion> Regions { get; } = new();
    public int ElementsInspected { get; set; }
    public int SkippedWithoutBounds { get; set; }
    public int SkippedOutsideFrame { get; set; }
    public string PropertyUsed { get; set; } = "";
    public string? Error { get; set; }
}
