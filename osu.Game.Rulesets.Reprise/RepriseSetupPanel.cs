using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Mixing;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.Reprise
{
    public partial class RepriseSetupPanel : PopupDialog, IKeyBindingHandler<GlobalAction>
    {
        // keep the hidden native buttons for DialogOverlay
        protected override void PopIn() { }

        protected override void PopOut()
        {
            if (IsLoaded && !closing)
                Close(() => { });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (State.Value == Visibility.Visible)
            {
                // let the graphs resample before revealing the panel
                revealPending = true;
                revealDeadline = Time.Current + 3000;
            }
        }

        private static readonly Color4 accent = new Color4(100, 255, 205, 255);
        private static readonly Color4 timelineBackground = new Color4(24, 31, 29, 255);
        private static readonly Color4 timeColour = new Color4(190, 177, 190, 255);

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(160);

        private readonly WorkingBeatmap working;
        private readonly Action<double, double, bool> play;
        private readonly Action cancel;
        private readonly string actionText;

        private readonly BindableDouble start = new BindableDouble();
        private readonly BindableDouble end = new BindableDouble();
        private readonly BindableDouble playhead = new BindableDouble();
        private readonly BindableBool showPlayhead = new BindableBool();
        private readonly BindableBool loop = new BindableBool();
        private readonly BindableBool remember = new BindableBool(true);
        private readonly BindableInt divisor = new BindableInt(4);
        private static readonly int[] snapChoices = { 0, 1, 2, 4, 6, 8 };
        private readonly BindableDouble zoom = new BindableDouble(1);
        private double zoomTarget = 1;
        private double zoomFrom = 1;
        private double zoomStarted;
        private bool zooming;
        private double duration;
        private volatile bool closing;
        private bool revealPending;
        private bool opened;
        private double revealDeadline;
        private volatile bool previewActive;
        private bool audioOwned;
        private double previousTrackTime;
        private bool previousTrackRunning;
        private Track? menuTrack;
        private DrawableTrack? menuDrawableTrack;
        private Track? previewTrack;
        private AudioMixer? previewMixer;
        private bool previewPrimed;
        private Task audioTask = Task.CompletedTask;
        private double lastRequestedPosition;
        private double lastSeekAt;
        private double lastObservedPosition;
        private double lastAudioProgress;
        private bool previewScrubbing;
        private bool audioFailureLogged;
        private Container dialog = null!;
        private osu.Game.Graphics.UserInterface.IconButton previewButton = null!;
        private MusicController musicController = null!;
        private AudioManager audioManager = null!;
        private BeatmapManager beatmapManager = null!;
        private IBindable<WorkingBeatmap> currentBeatmap = null!;
        private bool restoreTrackControl;
        private bool previousTrackControl;
        private const long max_preferences_bytes = 8 * 1024 * 1024;
        private string settingsPath = null!;
        private bool preferencesReadable = true;
        private ReprisePreferences preferences = new ReprisePreferences();
        private string mapKey = "";
        private WaveformSelector firstWave = null!;
        private WaveformSelector lastWave = null!;

        public RepriseSetupPanel(WorkingBeatmap working, Action<double, double, bool> apply, string actionText = "Apply")
        {
            this.working = working;
            this.actionText = actionText;
            play = (from, to, repeat) => Close(() =>
            {
                if (State.Value != Visibility.Visible) return;
                savePreferences(true);
                apply(from, to, repeat);
                Hide();
            });
            cancel = () => Close(Hide);

            base.Content.Hide();
            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton { Text = actionText, HideDialogOnAction = false, Action = () => { } },
                new PopupDialogCancelButton { Text = "Cancel", HideDialogOnAction = false, Action = cancel }
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, Storage storage, MusicController music, AudioManager audio,
                          BeatmapManager beatmaps, IBindable<WorkingBeatmap> selectedBeatmap)
        {
            var map = working.Beatmap;
            duration = Math.Max(1, Math.Ceiling(map.HitObjects.Select(o => o.GetEndTime()).Where(double.IsFinite).DefaultIfEmpty(0).Max()));
            start.MinValue = end.MinValue = 0;
            start.MaxValue = end.MaxValue = duration;
            end.Value = duration;
            playhead.MaxValue = duration;
            musicController = music;
            audioManager = audio;
            beatmapManager = beatmaps;
            // own a bound copy; drawable disposal unbinds fields
            currentBeatmap = selectedBeatmap.GetBoundCopy();
            settingsPath = storage.GetFullPath("reprise-ruleset-sections.json");
            mapKey = working.BeatmapInfo.Hash ?? string.Empty;
            loadPreferences(storage.GetFullPath("practice-ruleset-sections.json"));

            var lengthLabel = timeLabel("");
            lengthLabel.Margin = new MarginPadding { Left = -1 };
            var objectLabel = label("", 15);
            var playButton = new RoundedButton
            {
                Text = actionText,
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                RelativeSizeAxes = Axes.X,
                Width = 0.57f,
                Height = 48,
                BackgroundColour = new Color4(107, 167, 66, 255),
                Action = () =>
                {
                    if (closing || !opened) return;
                    firstWave.FinishSeek();
                    lastWave.FinishSeek();
                    if (RepriseRange.IsTooShort(map, start.Value, end.Value) ||
                        !map.HitObjects.Any(o => RepriseRange.Includes(o, start.Value, end.Value)))
                        return;
                    play(start.Value, end.Value, loop.Value);
                }
            };
            var loopToggle = new OsuCheckbox { LabelText = "Loop section" };
            loopToggle.Current.BindTo(loop);
            var rememberToggle = new OsuCheckbox { LabelText = "Remember section" };
            rememberToggle.Current.BindTo(remember);

            previewButton = new osu.Game.Graphics.UserInterface.IconButton
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Scale = new Vector2(1.2f),
                IconScale = new Vector2(1.2f),
                Icon = FontAwesome.Regular.PlayCircle,
                Action = togglePreview
            };

            previewButton.Enabled.Value = false;
            firstWave = new WaveformSelector(working, start, setStart, duration, divisor, playhead, showPlayhead, zoom, adjustZoom, adjustDivisor);
            lastWave = new WaveformSelector(working, end, setEnd, duration, divisor, playhead, showPlayhead, zoom, adjustZoom, adjustDivisor);
            var overview = new Overview(working, duration, start, end, setStart, setEnd, divisor, playhead, showPlayhead, beginPreviewScrub, scrubPreview, finishPreviewScrub, () =>
            {
                firstWave.StopSeek();
                lastWave.StopSeek();
            });

            AddInternal(dialog = new Container
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 20,
                    CornerExponent = 2.5f,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Type = EdgeEffectType.Shadow,
                        Colour = Color4.Black.Opacity(0.2f),
                        Radius = 14
                    },
                    Alpha = 0.001f,
                    Scale = new Vector2(0.7f),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4Extensions.FromHex("221a21")
                        },
                        new Triangles
                        {
                            RelativeSizeAxes = Axes.Both,
                            ColourLight = Color4Extensions.FromHex("271e26"),
                            ColourDark = Color4Extensions.FromHex("1e171e"),
                            TriangleScale = 4,
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 9),
                            Padding = new MarginPadding(20),
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 42,
                                    Child = new OsuSpriteText
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Text = "Reprise Setup",
                                        Font = OsuFont.Torus.With(size: 32, weight: FontWeight.SemiBold)
                                    }
                                },
                                header("Beatmap overview", timeLabel(format(duration))),
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 38,
                                    Children = new Drawable[]
                                    {
                                        previewButton,
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Padding = new MarginPadding { Left = 52 },
                                            Child = overview
                                        }
                                    }
                                },
                                createSnapRow(),
                                header("Start position", new TimestampField(start, firstWave.SeekPrecisely)),
                                firstWave,
                                header("End position", new TimestampField(end, lastWave.SeekPrecisely)),
                                lastWave,
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 74,
                                    Children = new Drawable[]
                                    {
                                        new FillFlowContainer
                                        {
                                            Direction = FillDirection.Vertical,
                                            AutoSizeAxes = Axes.Both,
                                            Spacing = new Vector2(0, 3),
                                            Children = new Drawable[]
                                            {
                                                label("Selected section", 14),
                                                lengthLabel,
                                                objectLabel
                                            }
                                        },
                                        new FillFlowContainer
                                        {
                                            Anchor = Anchor.TopRight,
                                            Origin = Anchor.TopRight,
                                            RelativeSizeAxes = Axes.X,
                                            Width = 0.57f,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Vertical,
                                            Spacing = new Vector2(0, 5),
                                            Children = new Drawable[]
                                            {
                                                toggleRow(loopToggle),
                                                toggleRow(rememberToggle)
                                            }
                                        }
                                    }
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 48,
                                    Children = new Drawable[]
                                    {
                                        new RoundedButton
                                        {
                                            Text = "Cancel",
                                            RelativeSizeAxes = Axes.X,
                                            Width = 0.415f,
                                            Height = 48,
                                            BackgroundColour = colours.Blue3,
                                            Action = cancel
                                        },
                                        playButton
                                    }
                                }
                            }
                        }
                    }
                });

            void updateLabels()
            {
                int count = map.HitObjects.Count(o => RepriseRange.Includes(o, start.Value, end.Value));
                lengthLabel.Text = format(roundTime(end.Value) - roundTime(start.Value));
                objectLabel.Text = $"{count} objects";
                bool tooShort = RepriseRange.IsTooShort(map, start.Value, end.Value);
                playButton.Enabled.Value = !tooShort && count > 0;
                playButton.TooltipText = tooShort
                    ? "Selected section is too short."
                    : count == 0 ? "No hit objects in the selected section." : string.Empty;
            }

            start.BindValueChanged(_ => updateLabels());
            end.BindValueChanged(_ => updateLabels());
            updateLabels();
        }

        public bool AudioReleaseComplete => !audioOwned && audioTask.IsCompleted;

        public bool WaveformsReady => firstWave?.WaveformReady == true && lastWave?.WaveformReady == true;

        public void Open()
        {
            if (closing || opened) return;
            opened = true;

            playhead.Value = start.Value;
            dialog.ScaleTo(0.7f).ScaleTo(1, 750, Easing.OutElasticHalf);
            dialog.FadeIn(500, Easing.OutQuint);

            // separate mixer to avoid the dialog low-pass
            if (!working.TrackLoaded) return;
            Track track = working.Track;
            if (track.IsDummyDevice) return;

            Track? isolated = null;
            AudioMixer? mixer = null;
            try
            {
                // track name is the audio storage path
                isolated = beatmapManager.BeatmapTrackStore.Get(track.Name);
                if (isolated == null || isolated.IsDummyDevice)
                    throw new InvalidOperationException("Reprise preview track is unavailable.");
                isolated.Volume.Value = 0;
                mixer = audioManager.CreateAudioMixer("Reprise preview");
                mixer.Add(isolated);
                isolated.Looping = false;
            }
            catch (Exception ex)
            {
                if (isolated != null)
                    enqueueAudio(() => disposePreview(isolated, mixer));
                else
                    mixer?.Dispose();
                Logger.Log($"Reprise preview initialization: {ex.Message}");
                return;
            }

            if (!musicController.AllowTrackControl.Disabled)
            {
                previousTrackControl = musicController.AllowTrackControl.Value;
                musicController.AllowTrackControl.Value = false;
                restoreTrackControl = true;
            }
            menuTrack = track;
            menuDrawableTrack = musicController.CurrentTrack;
            previewTrack = isolated;
            previewMixer = mixer;
            previousTrackTime = track.CurrentTime;
            previousTrackRunning = track.IsRunning;
            audioOwned = true;
            enqueueAudio(track.StopAsync);
        }

        private void Close(Action complete)
        {
            if (closing) return;
            closing = true;
            firstWave.FinishSeek();
            lastWave.FinishSeek();
            // save prefs on cancel too, range only on play
            savePreferences(false);
            if (audioOwned)
                stopPreview();
            releaseAudio();
            previewButton.Enabled.Value = false;
            dialog.ScaleTo(0.7f, 500, Easing.Out).FadeOut(500, Easing.OutQuint);
            Scheduler.AddDelayed(finishClose, 500);

            void finishClose()
            {
                // wait for the audio queue to drain
                if (!audioTask.IsCompleted)
                {
                    Scheduler.AddDelayed(finishClose, 15);
                    return;
                }
                if (audioTask.IsFaulted)
                    Logger.Log($"Reprise preview close: {audioTask.Exception?.GetBaseException().Message}");
                complete();
            }
        }

        private void releaseAudio()
        {
            if (audioOwned && previewTrack is Track track)
            {
                previewActive = false;
                previewScrubbing = false;
                Track? menu = menuTrack;
                DrawableTrack? menuDrawable = menuDrawableTrack;
                AudioMixer? mixer = previewMixer;
                bool restoreMenu = ReferenceEquals(working, currentBeatmap.Value);
                double restoreTime = previousTrackTime;
                bool restoreRunning = previousTrackRunning;
                enqueueAudio(async () =>
                {
                    try
                    {
                        await disposePreview(track, mixer).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (restoreMenu && menu != null && !menu.IsDisposed &&
                            ReferenceEquals(menuDrawable, musicController.CurrentTrack))
                        {
                            await menu.SeekAsync(restoreTime).ConfigureAwait(false);
                            if (restoreRunning && !menu.IsDisposed &&
                                ReferenceEquals(menuDrawable, musicController.CurrentTrack))
                                await menu.StartAsync().ConfigureAwait(false);
                        }
                    }
                });
                audioOwned = false;
                previewTrack = null;
                previewMixer = null;
                menuTrack = null;
                menuDrawableTrack = null;
            }
            if (restoreTrackControl)
            {
                restoreTrackControl = false;
                if (!musicController.AllowTrackControl.Disabled)
                    musicController.AllowTrackControl.Value = previousTrackControl;
            }
        }

        private static async Task disposePreview(Track track, AudioMixer? mixer)
        {
            try
            {
                await track.StopAsync().ConfigureAwait(false);
            }
            finally
            {
                // dispose is queued; free the track before its mixer
                track.Dispose();
                for (int i = 0; i < 200 && !track.IsDisposed; i++)
                    await Task.Delay(10).ConfigureAwait(false);

                if (track.IsDisposed)
                    mixer?.Dispose();
                else
                    Logger.Log("Reprise preview: decoder disposal timed out; retaining mixer for safety.");
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                closing = true;
                if (audioOwned)
                    releaseAudio();
            }
            base.Dispose(isDisposing);
        }

        private void enqueueAudio(Func<Task> action)
        {
            audioTask = runAudio(audioTask, action);
        }

        private static async Task runAudio(Task previous, Func<Task> action)
        {
            try { await previous.ConfigureAwait(false); }
            catch (Exception ex) { Logger.Log($"Reprise preview audio: {ex.Message}"); }
            await action().ConfigureAwait(false);
        }

        private void togglePreview()
        {
            if (closing || !audioOwned || previewTrack == null || !previewTrack.IsLoaded) return;
            if (previewActive)
            {
                stopPreview();
                return;
            }
            if (!audioTask.IsCompleted) return;

            firstWave.FinishSeek();
            lastWave.FinishSeek();
            if (start.Value >= previewTrack.Length || end.Value <= start.Value) return;
            previewActive = true;
            audioFailureLogged = false;
            showPlayhead.Value = true;
            previewButton.Icon = FontAwesome.Regular.StopCircle;
            seekAudio(start.Value);
        }

        private void seekAudio(double position)
        {
            if (previewTrack is not Track track || !previewActive) return;
            position = Math.Clamp(position, 0, Math.Max(0, track.Length - 1));
            lastRequestedPosition = position;
            lastSeekAt = Time.Current;
            playhead.Value = Math.Clamp(position, start.Value, end.Value);
            lastObservedPosition = double.NaN;
            lastAudioProgress = Time.Current;
            enqueueAudio(async () =>
            {
                if (closing || !previewActive)
                    return;

                // prime the muted channel before its first seek
                track.Volume.Value = 0;
                if (!previewPrimed)
                {
                    await track.StartAsync().ConfigureAwait(false);
                    await track.StopAsync().ConfigureAwait(false);
                    previewPrimed = true;
                }
                else
                    await track.StopAsync().ConfigureAwait(false);

                bool accepted = await track.SeekAsync(position).ConfigureAwait(false);
                if (!accepted || Math.Abs(track.CurrentTime - position) > 250)
                {
                    // seek can report success before the mixer moves
                    await track.StartAsync().ConfigureAwait(false);
                    accepted = await track.SeekAsync(position).ConfigureAwait(false);
                    if (!accepted || Math.Abs(track.CurrentTime - position) > 250)
                    {
                        await track.StopAsync().ConfigureAwait(false);
                        throw new InvalidOperationException($"Preview seek failed: wanted {position:F0} ms, observed {track.CurrentTime:F0} ms.");
                    }
                }
                else
                    await track.StartAsync().ConfigureAwait(false);

                if (closing || !previewActive)
                    await track.StopAsync().ConfigureAwait(false);
                else
                    track.Volume.Value = 1;
            });
        }

        private void stopPreview()
        {
            previewActive = false;
            previewScrubbing = false;
            if (audioOwned && previewTrack is Track track)
                enqueueAudio(track.StopAsync);
            playhead.Value = start.Value;
            showPlayhead.Value = false;
            previewButton.Icon = FontAwesome.Regular.PlayCircle;
        }

        private void beginPreviewScrub()
        {
            if (previewActive) previewScrubbing = true;
        }

        private void scrubPreview(double time)
        {
            if (previewActive && previewScrubbing)
                playhead.Value = Math.Clamp(time, start.Value, Math.Max(start.Value, end.Value - 1));
        }

        private void finishPreviewScrub()
        {
            if (!previewScrubbing) return;
            previewScrubbing = false;
            if (previewActive) seekAudio(playhead.Value);
        }

        private void adjustZoom(double delta)
        {
            zoomFrom = zoom.Value;
            zoomTarget = Math.Clamp(zoomTarget * Math.Pow(1.25, delta), 0.5, 6);
            zoomStarted = Time.Current;
            zooming = true;
        }

        private void adjustDivisor(int direction)
        {
            int index = Array.IndexOf(snapChoices, divisor.Value);
            divisor.Value = snapChoices[Math.Clamp(index + direction, 0, snapChoices.Length - 1)];
        }

        protected override void Update()
        {
            base.Update();
            if (revealPending && !closing && State.Value == Visibility.Visible &&
                (WaveformsReady || Time.Current >= revealDeadline))
            {
                revealPending = false;
                Open();
            }
            if (zooming)
            {
                double progress = Math.Clamp((Time.Current - zoomStarted) / 220, 0, 1);
                zoom.Value = zoomFrom + (zoomTarget - zoomFrom) * (1 - Math.Pow(1 - progress, 5));
                if (progress >= 1)
                {
                    zooming = false;
                    firstWave.CommitZoom();
                    lastWave.CommitZoom();
                }
            }
            if (closing || !audioOwned || previewTrack is not Track track) return;

            previewButton.Enabled.Value = track.IsLoaded;
            if (!track.IsLoaded) return;

            if (!audioTask.IsCompleted)
            {
                lastAudioProgress = Time.Current;
                return;
            }
            if (audioTask.IsFaulted && !audioFailureLogged)
            {
                audioFailureLogged = true;
                Logger.Log($"Reprise preview stopped: {audioTask.Exception?.GetBaseException().Message}");
                if (previewActive) stopPreview();
                return;
            }
            if (!previewActive)
            {
                playhead.Value = start.Value;
                return;
            }
            if (previewScrubbing) return;

            double position = track.CurrentTime;
            double previewEnd = Math.Min(end.Value, track.Length);
            if (start.Value >= previewEnd)
            {
                stopPreview();
                return;
            }
            // allow for a stale clock sample after seeking
            if (Time.Current - lastSeekAt < 50 && Math.Abs(position - lastRequestedPosition) > 100)
                return;
            if (position >= previewEnd || track.HasCompleted)
            {
                if (loop.Value && previewEnd - start.Value >= 50 && Time.Current - lastSeekAt >= 30)
                    seekAudio(start.Value);
                else
                    stopPreview();
                return;
            }
            // only reseek if the start marker moved forward
            if (position < start.Value - 100 && start.Value > lastRequestedPosition + 1)
            {
                seekAudio(start.Value);
                return;
            }
            if (double.IsNaN(lastObservedPosition) || Math.Abs(position - lastObservedPosition) > 0.5)
            {
                lastObservedPosition = position;
                lastAudioProgress = Time.Current;
            }
            else if (Time.Current - lastAudioProgress > 1500)
            {
                Logger.Log("Reprise preview stopped because the audio clock stalled.");
                stopPreview();
                return;
            }
            playhead.Value = Math.Clamp(position, start.Value, end.Value);
        }

        private void loadPreferences(string legacyPath)
        {
            try
            {
                // read the old file once if reprise has no saved sections yet
                string sourcePath = File.Exists(settingsPath) ? settingsPath : legacyPath;
                if (File.Exists(sourcePath))
                {
                    using var stream = File.OpenRead(sourcePath);
                    if (stream.Length > max_preferences_bytes)
                        throw new IOException("Reprise preferences exceed 8 MiB.");

                    preferences = JsonSerializer.Deserialize<ReprisePreferences>(stream) ?? new ReprisePreferences();
                }

                preferences.Sections ??= new Dictionary<string, SavedSection>();
                remember.Value = preferences.Remember;
                loop.Value = preferences.Loop;
                divisor.Value = snapChoices.Contains(preferences.Divisor) ? preferences.Divisor : 4;
                zoom.Value = zoomTarget = double.IsFinite(preferences.Zoom) ? Math.Clamp(preferences.Zoom, 0.5, 6) : 1;
                if (remember.Value && !string.IsNullOrEmpty(mapKey) && preferences.Sections.TryGetValue(mapKey, out var saved)
                    && saved != null && double.IsFinite(saved.Start) && double.IsFinite(saved.End) && saved.End > saved.Start)
                {
                    setEnd(saved.End);
                    setStart(saved.Start);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Logger.Log($"Reprise preferences could not be read: {ex.Message}");
                preferences = new ReprisePreferences();
                preferencesReadable = false;
            }
        }

        private void savePreferences(bool launch)
        {
            if (!preferencesReadable)
                return;

            preferences.Remember = remember.Value;
            preferences.Loop = loop.Value;
            preferences.Divisor = divisor.Value;
            preferences.Zoom = zoomTarget;
            if (launch && remember.Value && !string.IsNullOrEmpty(mapKey))
                preferences.Sections[mapKey] = new SavedSection { Start = start.Value, End = end.Value };

            string temporary = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    JsonSerializer.Serialize(stream, preferences);
                    if (stream.Length > max_preferences_bytes)
                        throw new IOException("Reprise preferences exceed 8 MiB.");
                }

                File.Move(temporary, settingsPath, true);
                created = false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Logger.Log($"Reprise preferences could not be saved: {ex.Message}");
            }
            finally
            {
                if (created)
                {
                    try { File.Delete(temporary); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        Logger.Log($"Reprise temporary file cleanup: {ex.Message}");
                    }
                }
            }
        }

        private sealed class ReprisePreferences
        {
            public ReprisePreferences() { }
            public bool Remember { get; set; } = true;
            public bool Loop { get; set; }
            public int Divisor { get; set; } = 4;
            public double Zoom { get; set; } = 1;
            public Dictionary<string, SavedSection> Sections { get; set; } = new Dictionary<string, SavedSection>();
        }

        private sealed class SavedSection
        {
            public SavedSection() { }
            public double Start { get; set; }
            public double End { get; set; }
        }

        private void setStart(double value)
        {
            if (double.IsFinite(value))
                start.Value = Math.Clamp(value, 0, Math.Max(0, end.Value - Math.Min(1, duration)));
        }

        private void setEnd(double value)
        {
            if (double.IsFinite(value))
                end.Value = Math.Clamp(value, Math.Min(duration, start.Value + Math.Min(1, duration)), duration);
        }

        private static OsuSpriteText label(string text, float size, FontWeight weight = FontWeight.Regular) => new OsuSpriteText
        {
            Text = text,
            Font = OsuFont.Torus.With(size: size, weight: weight)
        };

        private static OsuSpriteText timeLabel(string text) => new OsuSpriteText
        {
            Text = text,
            Font = OsuFont.Torus.With(size: 25, fixedWidth: true, weight: FontWeight.Light),
            Colour = timeColour,
            Spacing = new Vector2(-1, 0)
        };

        private static double roundTime(double milliseconds) => Math.Round(milliseconds, MidpointRounding.AwayFromZero);
        private static string format(double milliseconds) => roundTime(Math.Max(0, milliseconds)).ToEditorFormattedString();

        private static Container header(string name, Drawable time)
        {
            time.Anchor = Anchor.CentreRight;
            time.Origin = Anchor.CentreRight;
            time.Y = -3;
            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 30,
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Text = name,
                        Font = OsuFont.Torus.With(size: 17, weight: FontWeight.SemiBold)
                    },
                    time
                }
            };
        }

        private static Container toggleRow(OsuCheckbox checkbox)
        {
            checkbox.Anchor = checkbox.Origin = Anchor.CentreLeft;
            return new Container
        {
            RelativeSizeAxes = Axes.X,
            Height = 32,
            Masking = true,
            CornerRadius = 5,
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(47, 42, 48, 255) },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 10 },
                    Child = checkbox
                }
            }
        };

        }

        private Container createSnapRow()
        {
            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 32,
                Child = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = "Beat snap",
                            Font = OsuFont.Torus.With(size: 15),
                            Colour = timeColour
                        },
                        new Container
                        {
                            Width = 270,
                            Height = 30,
                            Masking = true,
                            CornerRadius = 15,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(23, 19, 24, 255) },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Padding = new MarginPadding(3),
                                    Children = snapChoices.Select(d => (Drawable)new SnapChoice(d, divisor)).ToArray()
                                }
                            }
                        }
                    }
                }
            };
        }

        private partial class SnapChoice : OsuClickableContainer
        {
            public SnapChoice(int value, BindableInt divisor)
                : base(HoverSampleSet.Button)
            {
                Size = new Vector2(44, 24);
                Masking = true;
                CornerRadius = 12;
                var background = new Box { RelativeSizeAxes = Axes.Both, Colour = accent, Alpha = 0 };
                var text = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = value == 0 ? "Off" : $"1/{value}",
                    Font = OsuFont.Torus.With(size: 15, weight: FontWeight.SemiBold)
                };
                AddRangeInternal(new Drawable[] { background, text });
                Action = () => divisor.Value = value;
                divisor.BindValueChanged(_ =>
                {
                    background.FadeTo(divisor.Value == value ? 0.22f : 0, 150, Easing.OutQuint);
                    text.FadeColour(divisor.Value == value ? accent : timeColour, 150, Easing.OutQuint);
                }, true);
            }
        }

        private partial class TimestampField : OsuClickableContainer
        {
            private readonly BindableDouble value;
            private readonly Action<double> set;
            private Container hover = null!;
            private OsuSpriteText display = null!;
            private TimestampTextBox input = null!;
            private bool editing;

            public TimestampField(BindableDouble value, Action<double> set)
                : base(HoverSampleSet.Button)
            {
                this.value = value;
                this.set = set;
                Size = new Vector2(112, 30);
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                AddRangeInternal(new Drawable[]
                {
                    hover = new Container
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Width = 112,
                        Height = 25,
                        X = 4,
                        Masking = true,
                        CornerRadius = 5,
                        Alpha = 0,
                        Child = new Box { RelativeSizeAxes = Axes.Both }
                    },
                    display = timeLabel(format(value.Value)),
                    input = new TimestampTextBox
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Width = 112,
                        Height = 25,
                        X = 4,
                        Alpha = 0,
                        CommitOnFocusLost = true,
                        SelectAllOnFocus = true,
                        Cancel = cancelEdit
                    }
                });
                display.Anchor = display.Origin = Anchor.CentreRight;
                display.X = 0;
                display.AlwaysPresent = true;
                Action = () =>
                {
                    if (editing) return;
                    editing = true;
                    display.Hide();
                    hover.FadeOut(100);
                    input.Text = format(value.Value);
                    input.Show();
                    Schedule(() =>
                    {
                        if (!editing) return;
                        GetContainingFocusManager()?.ChangeFocus(input);
                        input.SelectAll();
                    });
                };
                value.BindValueChanged(_ => display.Text = format(value.Value), true);
                input.OnCommit += (_, _) =>
                {
                    if (!editing) return;
                    try
                    {
                        if (EditorTimestampParser.TryParse(input.Text.Trim(), out var parsed, out _))
                            set(parsed.Value.TotalMilliseconds);
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is OverflowException) { }
                    cancelEdit();
                };
            }

            private void cancelEdit()
            {
                if (!editing) return;
                editing = false;
                display.Show();
                input.Hide();
                hover.FadeTo(IsHovered ? 0.12f : 0, 100, Easing.OutQuint);
                GetContainingFocusManager()?.ChangeFocus(null);
            }

            protected override void Update()
            {
                base.Update();
                if (!editing && display.DrawWidth > 0)
                    Width = hover.Width = input.Width = display.DrawWidth + 8;
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (!editing) hover.FadeTo(0.12f, 200, Easing.OutQuint);
                display.FadeColour(Color4.White, 200, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hover.FadeOut(200, Easing.OutQuint);
                display.FadeColour(timeColour, 200, Easing.OutQuint);
                base.OnHoverLost(e);
            }

            private partial class TimestampTextBox : OsuTextBox
            {
                public Action? Cancel { get; set; }

                public TimestampTextBox()
                {
                    TextContainer.Height = 0.8f;
                    TextFlow.Spacing = new Vector2(-1, 0);
                }

                protected override float LeftRightPadding => 4;
                protected override FontUsage Font => OsuFont.Torus.With(size: 25, fixedWidth: true, weight: FontWeight.Light);

                protected override bool OnKeyDown(KeyDownEvent e)
                {
                    if (e.Key == Key.Escape)
                    {
                        Cancel?.Invoke();
                        return true;
                    }
                    return base.OnKeyDown(e);
                }
            }
        }

        protected override bool OnMouseDown(MouseDownEvent e) => true;
        protected override bool OnClick(ClickEvent e) => true;
        // alt+wheel controls volume outside the waveforms
        protected override bool OnScroll(ScrollEvent e)
            => !(e.AltPressed && !e.ControlPressed && !e.ShiftPressed && !e.SuperPressed);

        private bool handlePreviewShortcut(UIEvent e, bool repeat)
        {
            if (closing || !audioOwned || GetContainingInputManager()?.FocusedDrawable is OsuTextBox)
                return false;

            // physical space, not every Select binding
            if (!e.CurrentState.Keyboard.Keys.SequenceEqual(new[] { Key.Space }))
                return false;

            Vector2 mouse = e.ScreenSpaceMousePosition;
            if (!dialog.ReceivePositionalInputAt(mouse))
                return false;

            if (!repeat)
                togglePreview();

            return true;
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            // Select can consume space before raw input
            if (e.Action == GlobalAction.Select)
            {
                if (GetContainingInputManager()?.FocusedDrawable is OsuTextBox)
                    return false;
                handlePreviewShortcut(e, e.Repeat);
                return true;
            }

            if (e.Action != GlobalAction.Back)
                return false;

            if (GetContainingInputManager()?.FocusedDrawable is OsuTextBox)
                return false;

            if (!e.Repeat)
                cancel();

            return true;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e) { }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            // fallback for a custom Select binding
            if (e.Key == Key.Space && handlePreviewShortcut(e, e.Repeat))
                return true;

            if (e.Key == Key.Escape)
            {
                if (GetContainingInputManager()?.FocusedDrawable is OsuTextBox)
                    return false;
                cancel();
                return true;
            }
            // skip native number-key shortcuts
            return false;
        }
    }
}
