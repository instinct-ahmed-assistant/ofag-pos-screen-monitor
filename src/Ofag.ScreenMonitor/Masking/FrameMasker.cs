namespace Ofag.ScreenMonitor.Masking;

/// <summary>
/// Paints every password region black and measures the result. Measuring is the point:
/// a mask that was applied but not measured is a claim, not a proof.
/// </summary>
public static class FrameMasker
{
    public static MaskReport Apply(RawBitmap frame, IReadOnlyList<MaskRegion> regions)
    {
        var report = new MaskReport();
        var before = frame.MeasureWhole();

        foreach (var region in regions)
        {
            if (region.IsEmpty) continue;

            var preMask = frame.MeasureRect(region.X, region.Y, region.Width, region.Height);
            frame.FillRectBlack(region.X, region.Y, region.Width, region.Height);
            var postMask = frame.MeasureRect(region.X, region.Y, region.Width, region.Height);

            report.Regions.Add(new RegionMetric
            {
                Region = region,
                PixelsInside = postMask.Pixels,
                BlackPixelsInside = postMask.BlackPixels,
                BlackPercentInside = postMask.BlackPercent,
                NonBlackPercentInsideBeforeMask = preMask.NonBlackPercent
            });
        }

        var after = frame.MeasureWhole();
        report.FramePixels = after.Pixels;
        report.FrameBlackPixelsAfterMask = after.BlackPixels;
        report.NonBlackPercentFrame = after.NonBlackPercent;
        report.NonBlackPercentFrameBeforeMask = before.NonBlackPercent;
        return report;
    }
}

public sealed class MaskReport
{
    public List<RegionMetric> Regions { get; } = new();
    public long FramePixels { get; set; }
    public long FrameBlackPixelsAfterMask { get; set; }
    public double NonBlackPercentFrame { get; set; }
    public double NonBlackPercentFrameBeforeMask { get; set; }

    public bool EveryRegionFullyBlack => Regions.Count > 0 && Regions.All(r => r.BlackPercentInside >= 100.0);
    public bool AnyRegionHeldTextBeforeMask => Regions.Any(r => r.NonBlackPercentInsideBeforeMask > 0);
    public double MinBlackPercentInside => Regions.Count == 0 ? 0 : Regions.Min(r => r.BlackPercentInside);
}

public sealed class RegionMetric
{
    public required MaskRegion Region { get; init; }
    public long PixelsInside { get; init; }
    public long BlackPixelsInside { get; init; }
    public double BlackPercentInside { get; init; }
    public double NonBlackPercentInsideBeforeMask { get; init; }
}
