using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Overlays;
using osu.Game.Overlays.Toolbar;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Select;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Reprise
{
    public partial class RepriseIcon : CompositeDrawable
    {
        private readonly Bindable<RulesetInfo> ruleset = new Bindable<RulesetInfo>();
        private readonly Bindable<IReadOnlyList<Mod>> mods = new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>());
        private OsuGame? game;
        private bool wasReprise;
        private bool activatePending;
        private bool welcomeShown;
        private string? welcomePath;

        public RepriseIcon()
        {
            Size = new Vector2(32);
        }

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer)
        {
            using var stream = typeof(RepriseIcon).Assembly.GetManifestResourceStream("Reprise.Icon.png");
            InternalChild = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Size = Vector2.One,
                Texture = Texture.FromStream(renderer, stream) ?? throw new InvalidOperationException("Reprise icon texture is missing.")
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // only the persistent toolbar icon watches mode switches
            Drawable? parent = Parent;
            while (parent != null && parent is not ToolbarRulesetTabButton)
                parent = parent.Parent;
            if (parent == null)
                return;

            var osu = Dependencies.Get<OsuGame>();
            var globalRuleset = osu?.Dependencies.Get<IBindable<RulesetInfo>>();
            var globalMods = osu?.Dependencies.Get<IBindable<IReadOnlyList<Mod>>>();
            if (osu == null || globalRuleset == null || globalMods == null)
                return;

            game = osu;
            ruleset.BindTarget = globalRuleset;
            mods.BindTarget = globalMods;
            ruleset.BindValueChanged(_ =>
            {
                bool reprise = ruleset.Value?.ShortName == "reprise";
                if (reprise != wasReprise)
                    activatePending = reprise;
                wasReprise = reprise;
            }, true);

            try
            {
                var storage = osu.Dependencies.Get<Storage>();
                if (storage != null)
                {
                    welcomePath = storage.GetFullPath("reprise-ruleset-welcome-seen");
                    welcomeShown = File.Exists(welcomePath);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Logger.Log($"Reprise welcome: {ex.Message}");
            }
        }

        protected override void Update()
        {
            base.Update();
            if (game == null || !wasReprise || ruleset.Disabled || mods.Disabled)
                return;
            if (game.ScreenStack?.CurrentScreen is not (MainMenu or SoloSongSelect))
                return;
            if (game.OverlayActivationMode.Value != OverlayActivation.All)
                return;

            // wait for the client's mod conversion to finish
            if (activatePending)
            {
                activatePending = false;
                if (!mods.Value.Any(m => m is PracticeMod))
                {
                    var practice = new PracticeMod();
                    var next = mods.Value.Where(m => ModUtils.CheckCompatibleSet(new Mod[] { practice, m })).Append(practice).ToArray();
                    if (ModUtils.CheckValidForGameplay(next, out _))
                        mods.Value = next;
                    else
                        Logger.Log("Reprise: could not select PR automatically.");
                }
            }

            if (welcomeShown || game.ScreenStack.CurrentScreen is not SoloSongSelect)
                return;

            // the dialog overlay may load after the toolbar
            var dialogs = game.Dependencies.Get<IDialogOverlay>();
            if (dialogs is not Drawable { IsLoaded: true } || dialogs.CurrentDialog != null)
                return;

            welcomeShown = true;
            dialogs.Push(new RepriseWelcomeDialog(game, welcomePath));
        }
    }
}
