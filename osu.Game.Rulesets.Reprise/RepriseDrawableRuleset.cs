using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Overlays;
using osu.Game.Rulesets.Configuration;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Reprise
{
    public partial class RepriseDrawableRuleset : DrawableOsuRuleset
    {
        public RepriseDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        protected override PassThroughInputManager CreateInputManager()
            => new OsuInputManager(new OsuRuleset().RulesetInfo);

        // reuse std config within this drawable only
        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(parent);
            dependencies.CacheAs<IRulesetConfigCache>(new SharedOsuConfigCache(parent.Get<IRulesetConfigCache>()));
            return base.CreateChildDependencies(dependencies);
        }

        private sealed class SharedOsuConfigCache : IRulesetConfigCache
        {
            private readonly IRulesetConfigCache source;

            public SharedOsuConfigCache(IRulesetConfigCache source)
            {
                this.source = source;
            }

            public IRulesetConfigManager? GetConfigFor(Ruleset ruleset)
                => source.GetConfigFor(ruleset is RepriseRuleset ? new OsuRuleset() : ruleset);
        }

        protected override ReplayRecorder CreateReplayRecorder(Score score)
            => Mods.OfType<PracticeMod>().Any() ? null! : base.CreateReplayRecorder(score);

        [BackgroundDependencyLoader(true)]
        private void load(IDialogOverlay? dialogs, IBindable<WorkingBeatmap>? selectedBeatmap)
        {
            var practiceMods = Mods.OfType<PracticeMod>().ToArray();
            foreach (var mod in practiceMods)
                mod.SetupDialogs = dialogs;

            // start decoding before opening setup
            if (practiceMods.Length == 0 || dialogs == null || selectedBeatmap == null)
                return;

            try
            {
                _ = selectedBeatmap.Value.Waveform;
            }
            catch (Exception ex)
            {
                Logger.Log($"Reprise waveform preload: {ex.Message}");
            }
        }
    }
}
