using System;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Overlays;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.Reprise
{
    public class PracticeMod : Mod, IApplicableToBeatmap, IApplicableToPlayer, IApplicableFailOverride, IApplicableToDrawableRuleset<OsuHitObject>
    {
        public override string Name => "Practice";
        public override string Acronym => "PR";
        public override ModType Type => ModType.Conversion;
        public override LocalisableString Description => "Practice a selected section of the beatmap.";
        public override bool Ranked => false;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        public BindableDouble StartTime { get; } = new BindableDouble(30)
        {
            MinValue = 0,
            MaxValue = 86400,
            Precision = 0.001
        };

        public BindableDouble Duration { get; } = new BindableDouble(10)
        {
            MinValue = 0.001,
            MaxValue = 86400,
            Precision = 0.001
        };

        public BindableBool Loop { get; } = new BindableBool(false);

        // first player is just for setup
        private bool hasSelectedRange;
        private DrawableRuleset<OsuHitObject>? gameplayDrawable;

        public void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            gameplayDrawable = drawableRuleset;
        }

        public override Type[] IncompatibleMods => new[]
        {
            typeof(ModFailCondition),
            typeof(OsuModTargetPractice),
            typeof(ModAutoplay)
        };

        public bool PerformFail() => false;
        public bool RestartOnFail => false;

        // not SettingSource props, so keep the range when cloning
        public override Mod DeepClone()
        {
            var clone = new PracticeMod();
            clone.StartTime.Value = StartTime.Value;
            clone.Duration.Value = Duration.Value;
            clone.Loop.Value = Loop.Value;
            clone.hasSelectedRange = hasSelectedRange;
            return clone;
        }

        public override void ResetSettingsToDefaults()
        {
            StartTime.Value = StartTime.Default;
            Duration.Value = Duration.Default;
            Loop.Value = Loop.Default;
            hasSelectedRange = false;
        }

        internal IDialogOverlay? SetupDialogs { get; set; }

        public void ApplyToPlayer(Player player)
        {
            if (player is not SoloPlayer)
                return;
            player.Configuration.AutomaticallySkipIntro = true;
            player.Configuration.ShowResults = false;
            player.Configuration.ShowLeaderboard = false;

            // conversion already happened; restart with the chosen range
            if (player.RestartCount == 0 && SetupDialogs is IDialogOverlay dialogs &&
                player.GetParentScreen() is PlayerLoader loader &&
                loader.GetParentScreen() is osu.Game.Screens.Select.SoloSongSelect)
            {
                player.Configuration.AutomaticallySkipIntro = false;
                player.OnGameplayStarted += beginSetup;
                return;

                void beginSetup()
                {
                    player.OnGameplayStarted -= beginSetup;
                    bool paused = player.Pause();
                    var wait = Stopwatch.StartNew();
                    RepriseSetupPanel? panel = null;
                    bool accepted = false;
                    double from = 0, to = 0;
                    bool repeat = false;
                    var working = player.Beatmap.Value;

                    player.OnUpdate += updateSetup;

                    void updateSetup(Drawable _)
                    {
                        if (!player.IsCurrentScreen())
                        {
                            player.OnUpdate -= updateSetup;
                            panel?.Hide();
                            return;
                        }

                        if (panel == null)
                        {
                            if (!paused || wait.ElapsedMilliseconds > 3000)
                            {
                                Logger.Log("Reprise auto setup: could not pause/open overlay; returning to song select.");
                                player.OnUpdate -= updateSetup;
                                player.Exit();
                                return;
                            }

                            // wait until pause allows dialogs
                            if (player.OverlayActivationMode.Value == OverlayActivation.Disabled || dialogs.CurrentDialog != null)
                                return;

                            if (!working.TrackLoaded || working.Beatmap.HitObjects.Count == 0)
                            {
                                player.OnUpdate -= updateSetup;
                                player.Exit();
                                return;
                            }

                            panel = new RepriseSetupPanel(working, (start, end, loop) =>
                            {
                                accepted = true;
                                from = start;
                                to = end;
                                repeat = loop;
                            }, "Play");
                            dialogs.Push(panel);
                            return;
                        }

                        // wait for audio release before restarting
                        if (panel.State.Value != Visibility.Hidden || !panel.AudioReleaseComplete)
                            return;

                        player.OnUpdate -= updateSetup;
                        if (accepted && ReferenceEquals(working, player.Beatmap.Value))
                        {
                            // update the loader's mod, not the gameplay clone
                            var source = player.Mods.Value.OfType<PracticeMod>().FirstOrDefault();
                            if (source != null)
                            {
                                source.StartTime.Value = from / 1000;
                                source.Duration.Value = (to - from) / 1000;
                                source.Loop.Value = repeat;
                                source.hasSelectedRange = true;
                                if (player.Restart(quickRestart: true))
                                    return;
                            }
                        }

                        player.Exit();
                    }
                }
            }

            if (!hasSelectedRange)
            {
                player.OnUpdate += abortUnconfigured;
                return;
            }

            var drawable = gameplayDrawable;
            if (drawable == null)
            {
                Logger.Log("Reprise: gameplay clock unavailable; returning to song select.");
                player.OnUpdate += abortUnconfigured;
                return;
            }

            // trim the empty tail, keep the full slider/spinner
            double effectiveEnd = player.GameplayState.Beatmap.HitObjects
                .Select(obj => obj.GetEndTime()).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Max();
            if (!double.IsFinite(effectiveEnd))
            {
                player.OnUpdate += abortUnconfigured;
                return;
            }

            player.OnUpdate += checkCompletion;

            void abortUnconfigured(Drawable _)
            {
                if (!player.IsCurrentScreen())
                    return;
                player.OnUpdate -= abortUnconfigured;
                Logger.Log("Reprise: no confirmed range; returning to song select.");
                player.Exit();
            }

            void checkCompletion(Drawable _)
            {
                if (!player.IsCurrentScreen())
                    return;

                // 300ms outro, up to 2s for pending judgements
                var clock = drawable.FrameStableClock;
                if (!clock.IsRunning || clock.IsPaused.Value)
                    return;

                double time = clock.CurrentTime;
                if (time < effectiveEnd + 300)
                    return;

                if (!player.GameplayState.ScoreProcessor.HasCompleted.Value && time < effectiveEnd + 2000)
                    return;

                player.OnUpdate -= checkCompletion;
                if (Loop.Value && player.Restart(quickRestart: true))
                    return;

                if (player.IsCurrentScreen())
                    player.Exit();
            }
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (!hasSelectedRange)
                return;

            if (beatmap is not Beatmap<OsuHitObject> osuBeatmap)
                throw new BeatmapInvalidForRulesetException("Reprise requires an osu! beatmap.");
            double start = StartTime.Value * 1000;
            double end = start + Duration.Value * 1000;
            if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start)
                throw new BeatmapInvalidForRulesetException("Invalid practice section.");

            var selected = osuBeatmap.HitObjects
                .Where(h => RepriseRange.Includes(h, start, end))
                .ToList();
            if (selected.Count == 0)
            {
                Logger.Log($"Reprise: selected range {start:F0}–{end:F0} ms contains no converted hit objects.");
                throw new BeatmapInvalidForRulesetException("The selected practice section contains no playable objects.");
            }

            osuBeatmap.HitObjects = selected;
        }
    }
}
