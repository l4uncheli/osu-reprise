using osu.Game.Beatmaps;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.Reprise
{
    internal static class RepriseRange
    {
        public static bool Includes(HitObject obj, double start, double end)
        {
            if (!double.IsFinite(obj.StartTime) || obj.StartTime > end + 1)
                return false;

            double objectEnd = obj.GetEndTime();
            return double.IsFinite(objectEnd) && (obj.StartTime >= start - 1 || objectEnd > start);
        }

        public static bool IsTooShort(IBeatmap beatmap, double start, double end)
        {
            if (!double.IsFinite(start) || !double.IsFinite(end) || end <= start)
                return true;

            double beatLength = beatmap.ControlPointInfo.TimingPointAt(start).BeatLength;
            return !double.IsFinite(beatLength) || beatLength <= 0 || end - start + 0.001 < beatLength;
        }
    }
}
