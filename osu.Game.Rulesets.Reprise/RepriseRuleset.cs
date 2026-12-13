using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.Configuration;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.Reprise
{
    public class RepriseRuleset : Ruleset
    {
        public override string Description => "Reprise";
        public override string ShortName => "reprise";
        public override string RulesetAPIVersionSupported =>
            CURRENT_RULESET_API_VERSION;

        public override Drawable CreateIcon() => new RepriseIcon();

        public override DrawableRuleset CreateDrawableRulesetWith(
            IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            => new RepriseDrawableRuleset(this, beatmap, mods);

        public override IBeatmapConverter CreateBeatmapConverter(
            IBeatmap beatmap)
            => new OsuBeatmapConverter(beatmap, this);

        public override IBeatmapProcessor CreateBeatmapProcessor(
            IBeatmap beatmap)
            => new OsuBeatmapProcessor(beatmap);

        public override DifficultyCalculator CreateDifficultyCalculator(
            IWorkingBeatmap beatmap)
            => new OsuDifficultyCalculator(RulesetInfo, beatmap);

        public override IEnumerable<Mod> GetModsFor(ModType type)
        {
            if (type == ModType.Conversion)
                yield return new PracticeMod();

            foreach (var mod in new OsuRuleset().GetModsFor(type))
                yield return mod;
        }

        public override IEnumerable<KeyBinding> GetDefaultKeyBindings(int variant = 0)
            => Array.Empty<KeyBinding>();

        public override LocalisableString GetVariantName(int variant)
            => variant == EDITOR_VARIANT ? base.GetVariantName(variant) : "Uses osu! key bindings";

        public override IRulesetConfigManager? CreateConfig(SettingsStore? settings) => null;

        public override ScoreProcessor CreateScoreProcessor()
            => new OsuScoreProcessor();

        public override HealthProcessor CreateHealthProcessor(double drainStartTime)
            => new OsuHealthProcessor(drainStartTime);

        public override ScoreMultiplierCalculator CreateScoreMultiplierCalculator(ScoreMultiplierContext context)
            => new OsuRuleset().CreateScoreMultiplierCalculator(context);

        public override ISkin? CreateSkinTransformer(
            ISkin skin, IBeatmap beatmap)
            => new OsuRuleset().CreateSkinTransformer(skin, beatmap);

        public override LocalisableString GetDisplayNameForHitResult(HitResult result)
            => new OsuRuleset().GetDisplayNameForHitResult(result);

        public override IEnumerable<HitResult> GetValidHitResults()
            => new OsuRuleset().GetValidHitResults();
    }
}
