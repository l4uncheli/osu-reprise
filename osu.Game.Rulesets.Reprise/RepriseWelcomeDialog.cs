using System;
using System.Collections.Generic;
using System.IO;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Dialog;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Reprise
{
    internal partial class RepriseWelcomeDialog : PopupDialog
    {
        private const string feedback_url = "https://github.com/l4uncheli/osu-reprise/issues";
        private static readonly Color4 muted = Color4Extensions.FromHex("b8aeb9");
        private readonly string? seenPath;
        private readonly Container panel;

        public RepriseWelcomeDialog(OsuGame game, string? seenPath)
        {
            this.seenPath = seenPath;
            base.Content.Hide();
            // native enter/escape fallback; the visible buttons live in our panel
            Buttons = new PopupDialogButton[] { new PopupDialogOkButton { Text = "Let's play!" } };

            var content = new List<Drawable>
            {
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 76,
                    Child = new RepriseIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Scale = new Vector2(2.15f),
                        Colour = Color4.White
                    }
                },
                heading("Welcome to Reprise!", 31),
                paragraph("Reprise lets you practise sections of beatmaps using your usual osu! settings and key bindings.", 18),
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 8,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4Extensions.FromHex("312932") },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 7),
                            Padding = new MarginPadding(14),
                            Children = new Drawable[]
                            {
                                heading("Practice (PR)", 19),
                                paragraph("Choose your mods and start a map to select a section. Loop it if you like. No failing, no ranked scores.", 16, muted)
                            }
                        }
                    }
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 8,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4Extensions.FromHex("3a2d25") },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 6),
                            Padding = new MarginPadding(14),
                            Children = new Drawable[]
                            {
                                heading("Early access", 18, Color4Extensions.FromHex("ffd19a")),
                                paragraph("Reprise is still in development. Expect bugs and changes between updates.", 16)
                            }
                        }
                    }
                }
            };

            if (!string.IsNullOrEmpty(feedback_url))
            {
                content.Add(paragraph("Found a bug or have an idea? I'd love to hear your feedback!", 16, muted));
                content.Add(new RoundedButton
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 38,
                    Text = "Feedback & bug reports",
                    BackgroundColour = Color4Extensions.FromHex("514658"),
                    Action = () => game.OpenUrlExternally(feedback_url)
                });
            }

            content.Add(new RoundedButton
            {
                RelativeSizeAxes = Axes.X,
                Height = 46,
                Text = "Let's play!",
                BackgroundColour = Color4Extensions.FromHex("3a926c"),
                Action = Hide
            });
            content.Add(paragraph("v0.1.0-alpha \u00B7 unofficial osu!lazer ruleset", 13, muted));

            AddInternal(panel = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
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
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4Extensions.FromHex("221a21") },
                    new Triangles
                    {
                        RelativeSizeAxes = Axes.Both,
                        ColourLight = Color4Extensions.FromHex("271e26"),
                        ColourDark = Color4Extensions.FromHex("1e171e"),
                        TriangleScale = 4
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 12),
                        Padding = new MarginPadding(24),
                        Children = content.ToArray()
                    }
                }
            });
        }

        private static OsuSpriteText heading(string text, float size, Color4? colour = null) => new OsuSpriteText
        {
            Anchor = Anchor.TopCentre,
            Origin = Anchor.TopCentre,
            Text = text,
            Colour = colour ?? Color4.White,
            Font = OsuFont.Torus.With(size: size, weight: FontWeight.SemiBold)
        };

        private static OsuTextFlowContainer paragraph(string text, float size, Color4? colour = null) => new OsuTextFlowContainer(t => t.Font = t.Font.With(size: size))
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            TextAnchor = Anchor.TopCentre,
            Colour = colour ?? Color4.White,
            Text = text
        };

        protected override void PopIn() { }

        protected override void PopOut()
        {
            panel?.ScaleTo(0.85f, EXIT_DURATION, Easing.Out).FadeOut(EXIT_DURATION, Easing.OutQuint);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (State.Value != Visibility.Visible)
                return;

            panel.ScaleTo(0.85f).ScaleTo(1, 650, Easing.OutElasticHalf);
            panel.FadeIn(ENTER_DURATION, Easing.OutQuint);
            if (seenPath == null)
                return;

            try
            {
                File.WriteAllText(seenPath, "1");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Logger.Log($"Reprise welcome: {ex.Message}");
            }
        }
    }
}
