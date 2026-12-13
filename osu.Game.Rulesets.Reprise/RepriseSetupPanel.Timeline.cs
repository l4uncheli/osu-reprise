using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Edit;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.Reprise
{
    public partial class RepriseSetupPanel
    {
        private partial class RepriseMarker : CentreMarker
        {
            private readonly Color4 markerColour;
            public RepriseMarker(Color4 colour)
            {
                markerColour = colour;
                Width = 9;
                TriangleHeightRatio = 0.55f;
            }
            protected override void LoadComplete()
            {
                base.LoadComplete();
                Colour = markerColour;
            }
        }

        private partial class ReadyWaveformGraph : WaveformGraph
        {
            public bool Ready { get; private set; }

            protected override void OnWaveformRegenerated(Waveform waveform)
            {
                base.OnWaveformRegenerated(waveform);
                Ready = waveform.GetPoints().Length > 0;
            }
        }

        private partial class Overview : CompositeDrawable
        {
            private readonly WorkingBeatmap working;
            private readonly double duration;
            private readonly BindableDouble start;
            private readonly BindableDouble end;
            private readonly Action<double> setStart;
            private readonly Action<double> setEnd;
            private Box selection = null!;
            private Box dimLeft = null!, dimRight = null!;
            private RepriseMarker startMarker = null!;
            private RepriseMarker endMarker = null!;
            private RepriseMarker previewMarker = null!;
            private readonly BindableInt divisor;
            private readonly BindableDouble playhead;
            private readonly BindableBool showPlayhead;
            private readonly Action beginScrub;
            private readonly Action<double> scrub;
            private readonly Action finishScrub;
            private readonly Action stopBoundarySeeks;
            private enum DragTarget { None, Start, End, Preview, Range }
            private double rangeDragStart, rangeDragLength, rangeDragMouseTime;
            private DragTarget dragTarget, hoverTarget;
            private bool dragInProgress;

            public Overview(WorkingBeatmap working, double duration, BindableDouble start, BindableDouble end,
                            Action<double> setStart, Action<double> setEnd, BindableInt divisor, BindableDouble playhead, BindableBool showPlayhead,
                            Action beginScrub, Action<double> scrub, Action finishScrub, Action stopBoundarySeeks)
            {
                this.working = working;
                this.duration = duration;
                this.start = start;
                this.end = end;
                this.setStart = setStart;
                this.setEnd = setEnd;
                this.divisor = divisor;
                this.playhead = playhead;
                this.showPlayhead = showPlayhead;
                this.beginScrub = beginScrub;
                this.scrub = scrub;
                this.finishScrub = finishScrub;
                this.stopBoundarySeeks = stopBoundarySeeks;

                RelativeSizeAxes = Axes.X;
                Height = 38;
                Masking = true;
                CornerRadius = 4;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                AddInternal(new Box { RelativeSizeAxes = Axes.Both, Colour = timelineBackground });

                AddInternal(new Box
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 1,
                    Colour = colours.Gray5
                });

                Color4 breakColour = new Color4(132, 145, 151, 255).Opacity(0.65f);
                Color4 kiaiColour = new Color4(193, 139, 255, 255);

                foreach (var b in working.Beatmap.Breaks)
                    addSpan(b.StartTime, b.EndTime, breakColour, 1);

                double? kiaiStart = null;

                foreach (var p in working.Beatmap.ControlPointInfo.EffectPoints)
                {
                    if (p.KiaiMode)
                        kiaiStart ??= p.Time;
                    else if (kiaiStart.HasValue)
                    {
                        addSpan(kiaiStart.Value, p.Time, kiaiColour, 0.30f);
                        kiaiStart = null;
                    }
                }

                if (kiaiStart.HasValue)
                    addSpan(kiaiStart.Value, duration, kiaiColour, 0.30f);

                AddInternal(dimLeft = new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black.Opacity(0.25f) });
                AddInternal(dimRight = new Box { RelativeSizeAxes = Axes.Both, RelativePositionAxes = Axes.X, Colour = Color4.Black.Opacity(0.25f) });
                AddInternal(selection = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    RelativePositionAxes = Axes.X,
                    Colour = accent.Opacity(0.18f)
                });

                AddInternal(startMarker = marker(accent));
                AddInternal(endMarker = marker(accent));
                AddInternal(previewMarker = marker(Color4.White));
                playhead.BindValueChanged(_ => updateSelection());
                showPlayhead.BindValueChanged(_ => updateSelection());

                start.BindValueChanged(_ => updateSelection());
                end.BindValueChanged(_ => updateSelection());
                updateSelection();

                void addSpan(double from, double to, Color4 colour, float height)
                {
                    from = Math.Clamp(from, 0, duration);
                    to = Math.Clamp(to, 0, duration);
                    if (!double.IsFinite(from) || !double.IsFinite(to) || to <= from)
                        return;

                    Drawable span = height < 1 ? new FastCircle() : new Box();
                    span.Anchor = span.Origin = Anchor.CentreLeft;
                    span.RelativeSizeAxes = Axes.Both;
                    span.RelativePositionAxes = Axes.X;
                    span.X = (float)(from / duration);
                    span.Width = (float)((to - from) / duration);
                    span.Height = height;
                    span.Colour = colour;
                    AddInternal(span);
                }
            }

            private static RepriseMarker marker(Color4 colour) => new RepriseMarker(colour)
            {
                RelativePositionAxes = Axes.X,
                RelativeSizeAxes = Axes.Y,
                Origin = Anchor.TopCentre,
                Width = 9
            };

            private void updateSelection()
            {
                selection.X = startMarker.X = (float)(start.Value / duration);
                endMarker.X = (float)(end.Value / duration);
                selection.Width = (float)((end.Value - start.Value) / duration);
                dimLeft.Width = startMarker.X;
                dimRight.X = endMarker.X;
                dimRight.Width = 1 - endMarker.X;
                previewMarker.X = (float)(playhead.Value / duration);
                previewMarker.Alpha = showPlayhead.Value ? 1 : 0;
            }

            private double timeAt(Vector2 screenPosition) =>
                Math.Clamp(ToLocalSpace(screenPosition).X / Math.Max(1, DrawWidth), 0, 1) * duration;

            private DragTarget targetAt(Vector2 screenPosition)
            {
                Vector2 local = ToLocalSpace(screenPosition);
                double width = Math.Max(1, DrawWidth);
                double startDistance = Math.Abs(local.X - start.Value / duration * width);
                double endDistance = Math.Abs(local.X - end.Value / duration * width);
                double headDistance = Math.Abs(local.X - playhead.Value / duration * width);
                const double hitRadius = 10;
                bool nearEdge = local.Y <= 8 || local.Y >= DrawHeight - 8;
                // tips grab boundaries, body grabs playhead
                if (showPlayhead.Value && !nearEdge && headDistance <= hitRadius && headDistance <= Math.Min(startDistance, endDistance) + 2)
                    return DragTarget.Preview;
                double startX = start.Value / duration * width;
                double endX = end.Value / duration * width;
                bool insideRange = local.X > startX && local.X < endX;
                // keep a drag zone even for tiny ranges
                if (!showPlayhead.Value && insideRange && !nearEdge && Math.Min(startDistance, endDistance) > Math.Min(hitRadius, (endX - startX) / 3))
                    return DragTarget.Range;
                if (Math.Min(startDistance, endDistance) <= hitRadius)
                    return startDistance <= endDistance ? DragTarget.Start : DragTarget.End;
                if (showPlayhead.Value)
                    return DragTarget.Preview;
                return insideRange ? DragTarget.Range : DragTarget.None;
            }

            private void highlight(DragTarget target)
            {
                if (hoverTarget == target) return;
                hoverTarget = target;
                startMarker.ResizeWidthTo(target == DragTarget.Start ? 13 : 9, 130, Easing.OutQuint);
                endMarker.ResizeWidthTo(target == DragTarget.End ? 13 : 9, 130, Easing.OutQuint);
                previewMarker.ResizeWidthTo(target == DragTarget.Preview ? 13 : 9, 130, Easing.OutQuint);
                selection.FadeColour(accent.Opacity(target == DragTarget.Range ? 0.30f : 0.18f), 130, Easing.OutQuint);
            }

            protected override bool OnMouseMove(MouseMoveEvent e)
            {
                if (!dragInProgress) highlight(targetAt(e.ScreenSpaceMousePosition));
                return base.OnMouseMove(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!dragInProgress) highlight(DragTarget.None);
                base.OnHoverLost(e);
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (e.Button != MouseButton.Left) return false;
                dragTarget = targetAt(e.ScreenSpaceMousePosition);
                highlight(dragTarget);
                if (dragTarget == DragTarget.Preview)
                {
                    beginScrub();
                    scrub(timeAt(e.ScreenSpaceMousePosition));
                }
                else if (dragTarget == DragTarget.Range)
                {
                    // freeze inertia before grabbing the range
                    stopBoundarySeeks();
                    rangeDragStart = start.Value;
                    rangeDragLength = end.Value - start.Value;
                    rangeDragMouseTime = timeAt(e.ScreenSpaceMousePosition);
                }
                return true;
            }

            protected override bool OnDragStart(DragStartEvent e)
            {
                dragInProgress = dragTarget != DragTarget.None;
                return dragInProgress;
            }

            protected override void OnDrag(DragEvent e) => change(timeAt(e.ScreenSpaceMousePosition));

            protected override void OnDragEnd(DragEndEvent e) => finishDrag();

            protected override void OnMouseUp(MouseUpEvent e)
            {
                // release outside the overview may not click
                if (e.Button == MouseButton.Left && !dragInProgress)
                    finishDrag();
                base.OnMouseUp(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                finishDrag();
                return true;
            }

            private void finishDrag()
            {
                if (dragTarget == DragTarget.Preview) finishScrub();
                else if (dragTarget == DragTarget.Range)
                {
                    // don't snap on click or at map edges
                    if (dragInProgress && divisor.Value > 0 && start.Value > 0.001 && end.Value < duration - 0.001)
                        moveRange(working.Beatmap.ControlPointInfo.GetClosestSnappedTime(start.Value, divisor.Value));
                }
                else if (divisor.Value > 0 && dragTarget != DragTarget.None)
                {
                    double time = dragTarget == DragTarget.Start ? start.Value : end.Value;
                    change(working.Beatmap.ControlPointInfo.GetClosestSnappedTime(time, divisor.Value));
                }
                dragInProgress = false;
                dragTarget = DragTarget.None;
                highlight(DragTarget.None);
            }

            private void change(double time)
            {
                if (dragTarget == DragTarget.Start) setStart(time);
                else if (dragTarget == DragTarget.End) setEnd(time);
                else if (dragTarget == DragTarget.Preview) scrub(time);
                else if (dragTarget == DragTarget.Range) moveRange(rangeDragStart + time - rangeDragMouseTime);
            }

            private void moveRange(double targetStart)
            {
                double newStart = Math.Clamp(targetStart, 0, Math.Max(0, duration - rangeDragLength));
                double newEnd = Math.Min(duration, newStart + rangeDragLength);

                // move the leading edge first to preserve length
                if (newStart >= start.Value)
                {
                    setEnd(newEnd);
                    setStart(newStart);
                }
                else
                {
                    setStart(newStart);
                    setEnd(newEnd);
                }
            }
        }

        private partial class WaveformSelector : CompositeDrawable, IBlockGlobalAltScrollVolume
        {
            private double window => 6000 / zoom.Value;
            private readonly BindableDouble zoom;
            private readonly Action<double> adjustZoom;
            private readonly Action<int> adjustDivisor;
            private double audioLength;
            private double scrollAccumulation;
            private double divisorAccumulation;
            private readonly WorkingBeatmap working;
            private readonly BindableDouble value;
            private readonly Action<double> setValue;
            private readonly double duration;
            private ReadyWaveformGraph graph = null!;
            public bool WaveformReady => graph?.Ready == true;
            private readonly List<FastCircle> ticks = new List<FastCircle>();
            private Container tickLayer = null!;
            private const int max_ticks = 4096;
            private RepriseMarker previewMarker = null!;
            private readonly BindableInt divisor;
            private readonly BindableDouble playhead;
            private readonly BindableBool showPlayhead;
            private OsuColour colours = null!;
            private double lastDragTime;
            private double lastDragValue;
            private double velocity;
            private bool seeking;
            private double seekFrom, seekTo, seekStart;
            private const double seekDuration = 260;
            private float mouseStart;
            private double timeStart;

            public WaveformSelector(WorkingBeatmap working, BindableDouble value, Action<double> setValue, double duration, BindableInt divisor, BindableDouble playhead, BindableBool showPlayhead,
                                    BindableDouble zoom, Action<double> adjustZoom, Action<int> adjustDivisor)
            {
                this.working = working;
                this.value = value;
                this.setValue = setValue;
                this.duration = duration;
                this.divisor = divisor;
                this.playhead = playhead;
                this.showPlayhead = showPlayhead;
                this.zoom = zoom;
                this.adjustZoom = adjustZoom;
                this.adjustDivisor = adjustDivisor;

                RelativeSizeAxes = Axes.X;
                Height = 82;
                Masking = true;
                CornerRadius = 5;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                this.colours = colours;
                AddInternal(new Box { RelativeSizeAxes = Axes.Both, Colour = timelineBackground });

                audioLength = working.Track.Length > 0 ? working.Track.Length : duration;

                AddInternal(graph = new ReadyWaveformGraph
                {
                    RelativeSizeAxes = Axes.Both,
                    RelativePositionAxes = Axes.X,
                    Waveform = working.Waveform,
                    Width = (float)(audioLength / window),
                    Resolution = 1,
                    BaseColour = colours.Blue.Opacity(0.25f),
                    LowColour = colours.BlueLighter,
                    MidColour = colours.BlueDark,
                    HighColour = colours.BlueDarker
                });

                AddInternal(tickLayer = new Container { RelativeSizeAxes = Axes.Both });

                AddInternal(new RepriseMarker(accent)
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    RelativeSizeAxes = Axes.Y
                });
                AddInternal(previewMarker = new RepriseMarker(Color4.White)
                {
                    RelativePositionAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Origin = Anchor.TopCentre,
                    Alpha = 0
                });
                divisor.BindValueChanged(_ => Scheduler.AddOnce(updateWindow));
                zoom.BindValueChanged(_ => Scheduler.AddOnce(updateWindow));
                playhead.BindValueChanged(_ => updatePreview());
                showPlayhead.BindValueChanged(_ => updatePreview());

                value.BindValueChanged(_ => Scheduler.AddOnce(updateWindow), true);
            }

            private void updateWindow()
            {
                graph.Scale = new Vector2((float)(audioLength / window) / Math.Max(0.0001f, graph.Width), 1);
                graph.X = 0.5f - (float)(value.Value / window);

                updatePreview();
                int used = 0;
                double from = value.Value - window / 2;
                double to = value.Value + window / 2;
                var points = working.Beatmap.ControlPointInfo.TimingPoints;

                for (int i = 0; i < points.Count && used < max_ticks; i++)
                {
                    var p = points[i];
                    double beat = p.BeatLength;
                    if (!(beat > 0) || !double.IsFinite(beat))
                        continue;

                    double until = i + 1 < points.Count ? points[i + 1].Time : duration;
                    if (until <= from || p.Time > to)
                        continue;

                    int divisions = Math.Max(1, divisor.Value);
                    double step = beat / divisions;
                    if (!(step > 0) || !double.IsFinite(p.Time))
                        continue;

                    double first = Math.Max(0, Math.Ceiling((Math.Max(0, from) - p.Time) / step));
                    if (!double.IsFinite(first) || first > int.MaxValue)
                        continue;

                    for (int offset = 0; offset < max_ticks && used < max_ticks; offset++)
                    {
                        double n = first + offset;
                        double t = p.Time + n * step;
                        if (n > int.MaxValue || !double.IsFinite(t) || t >= until || t > to)
                            break;

                        if (t < 0)
                            continue;

                        int sub = BindableBeatDivisor.GetDivisorForBeatIndex((int)n, divisions);
                        bool measure = n % (Math.Max(1, p.TimeSignature.Numerator) * divisions) == 0;
                        Vector2 size = measure ? new Vector2(1.3f, 1) : BindableBeatDivisor.GetSize(sub);

                        if (used == ticks.Count)
                        {
                            var newTick = new FastCircle
                            {
                                RelativePositionAxes = Axes.X,
                                RelativeSizeAxes = Axes.Y,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.Centre,
                                Width = 1
                            };
                            ticks.Add(newTick);
                            tickLayer.Add(newTick);
                        }
                        var tick = ticks[used++];
                        tick.X = (float)((t - from) / window);
                        tick.Height = size.Y;
                        tick.Width = 3 * size.X;
                        tick.Colour = BindableBeatDivisor.GetColourFor(sub, colours);
                        tick.Alpha = 0.9f;
                    }
                }

                for (int i = used; i < ticks.Count; i++)
                    ticks[i].Alpha = 0;
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (e.Button != MouseButton.Left)
                    return false;

                seeking = false;
                velocity = 0;
                lastDragTime = Time.Current;
                lastDragValue = value.Value;
                mouseStart = ToLocalSpace(e.ScreenSpaceMousePosition).X;
                timeStart = value.Value;
                return true;
            }

            protected override bool OnDragStart(DragStartEvent e) => true;

            protected override void OnDrag(DragEvent e)
            {
                double offset = (ToLocalSpace(e.ScreenSpaceMousePosition).X - mouseStart) / Math.Max(1, DrawWidth) * window;
                setValue(timeStart - offset);
                double elapsed = Time.Current - lastDragTime;
                if (elapsed > 0)
                    velocity = 0.45 * velocity + 0.55 * (value.Value - lastDragValue) / elapsed;
                lastDragTime = Time.Current;
                lastDragValue = value.Value;
            }

            protected override bool OnClick(ClickEvent e)
            {
                double offset = (ToLocalSpace(e.ScreenSpaceMousePosition).X / Math.Max(1, DrawWidth) - 0.5) * window;
                seek(value.Value + offset, true);
                return true;
            }

            protected override bool OnScroll(ScrollEvent e)
            {
                double delta = e.ScrollDelta.Y + e.ScrollDelta.X;
                if (!double.IsFinite(delta))
                    return true;

                delta = Math.Clamp(delta, -32, 32);
                if (e.AltPressed)
                {
                    adjustZoom(delta);
                    return true;
                }
                if (e.ControlPressed)
                {
                    divisorAccumulation += delta;
                    while (Math.Abs(divisorAccumulation) >= 1)
                    {
                        int direction = Math.Sign(divisorAccumulation);
                        adjustDivisor(direction);
                        divisorAccumulation -= direction;
                    }
                    return true;
                }
                scrollAccumulation += delta;
                while (Math.Abs(scrollAccumulation) >= 1)
                {
                    int direction = -Math.Sign(scrollAccumulation);
                    scrollAccumulation += direction;
                    double current = seeking ? seekTo : value.Value;
                    int steps = e.ShiftPressed ? 4 : 1;
                    if (divisor.Value == 0)
                    {
                        seek(current + direction * 100 * steps, false);
                        continue;
                    }

                    // step through timing changes one tick at a time
                    var points = working.Beatmap.ControlPointInfo;
                    for (int i = 0; i < steps; i++)
                    {
                        var timing = points.TimingPointAt(current);
                        if (direction < 0 && Math.Abs(timing.Time - current) < 0.001)
                            timing = points.TimingPointAt(current - 1);
                        double step = timing.BeatLength / divisor.Value;
                        if (!(step > 0) || !double.IsFinite(step))
                            break;

                        double index = (current - timing.Time) / step;
                        double nextIndex = direction > 0 ? Math.Floor(index + 0.000001) + 1 : Math.Ceiling(index - 0.000001) - 1;
                        double target = timing.Time + nextIndex * step;
                        var following = points.TimingPointAfter(timing.Time);
                        if (direction > 0 && following != null)
                            target = Math.Min(target, following.Time);
                        if (direction < 0 && points.TimingPoints.Count > 0 && !ReferenceEquals(timing, points.TimingPoints[0]))
                            target = Math.Max(target, timing.Time);
                        current = Math.Clamp(target, 0, duration);
                    }
                    seek(current, false);
                }
                return true;
            }

            public void CommitZoom()
            {
                // resample after zoom settles
                graph.Width = (float)(audioLength / window);
                graph.Scale = Vector2.One;
                updateWindow();
            }

            private void updatePreview()
            {
                float x = 0.5f + (float)((playhead.Value - value.Value) / window);
                previewMarker.X = x;
                previewMarker.Alpha = showPlayhead.Value && x >= 0 && x <= 1 ? 1 : 0;
            }

            protected override void OnDragEnd(DragEndEvent e)
            {
                double inertia = Time.Current - lastDragTime < 100 ? Math.Clamp(velocity * 90, -1800, 1800) : 0;
                seek(value.Value + inertia, true);
            }

            public void SeekPrecisely(double time) => seek(time, false);

            private void seek(double target, bool snap)
            {
                if (!double.IsFinite(target)) return;
                target = Math.Clamp(target, 0, duration);
                if (snap && divisor.Value > 0)
                    target = working.Beatmap.ControlPointInfo.GetClosestSnappedTime(target, divisor.Value);
                seekFrom = value.Value;
                seekTo = Math.Clamp(target, 0, duration);
                seekStart = Time.Current;
                seeking = true;
            }

            public void StopSeek() => seeking = false;

            public void FinishSeek()
            {
                if (!seeking) return;
                seeking = false;
                setValue(seekTo);
            }

            protected override void Update()
            {
                base.Update();
                if (!seeking) return;
                double progress = Math.Clamp((Time.Current - seekStart) / seekDuration, 0, 1);
                setValue(seekFrom + (seekTo - seekFrom) * (1 - Math.Pow(1 - progress, 5)));
                if (progress >= 1) FinishSeek();
            }
        }
    }
}
