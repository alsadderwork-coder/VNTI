using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using Google.Android.Material.BottomNavigation;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Platform;
using Vnti.Wallet.App.Pages;
using Color = Microsoft.Maui.Graphics.Color;
using Paint = Android.Graphics.Paint;
using View = Android.Views.View;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// The tab bar of the app (ADR-098, Ahmad 31 December 2026): only the open page has its word, beside its icon in a pill of the
/// country's colour, so no word is ever cut off; the others are larger icons, read out by a screen reader. Android's own bar
/// has no such look. It stays underneath and does the work: the pages, the Back key and the place above the keyboard are as before.
/// </summary>
internal sealed class TabBarRenderer : ShellRenderer
{
    protected override IShellBottomNavViewAppearanceTracker CreateBottomNavViewAppearanceTracker(ShellItem shellItem) => new Look(this, shellItem);

    private sealed class Look : ShellBottomNavViewAppearanceTracker
    {
        private const int BarHeight = 68;
        private const int PillHeight = 48;
        private const int IconSize = 26;

        /// <summary>Larger text of the phone makes the word larger up to here; beyond it the other icons would have no room.</summary>
        private const float LargestScale = 1.4f;

        private readonly ShellItem _item;
        private LinearLayout? _row;
        private BottomNavigationView? _bar;
        private ColorStateList? _others;

        public Look(IShellContext context, ShellItem item)
            : base(context, item)
        {
            _item = item;
            _item.PropertyChanged += Moved;
        }

        public override void SetAppearance(BottomNavigationView bottomView, IShellAppearanceElement appearance)
        {
            base.SetAppearance(bottomView, appearance);
            _others = ColorStateList.ValueOf((appearance.EffectiveTabBarUnselectedColor ?? Ui.Color("Muted", Colors.Gray)).ToPlatform());
            Draw(bottomView);
        }

        public override void ResetAppearance(BottomNavigationView bottomView)
        {
            base.ResetAppearance(bottomView);
            Draw(bottomView);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _item.PropertyChanged -= Moved;
                _bar = null;
                _row = null;
            }

            base.Dispose(disposing);
        }

        private void Moved(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ShellItem.CurrentItem) && _bar is { Handle: not 0 } bar)
            {
                Draw(bar);
            }
        }

        private void Draw(BottomNavigationView bar)
        {
            if (bar.Context is not { } context)
            {
                return;
            }

            if (_row is null || !ReferenceEquals(_bar, bar))
            {
                _bar = bar;
                _row = new LinearLayout(context) { Orientation = global::Android.Widget.Orientation.Horizontal };
                _row.SetGravity(GravityFlags.Center);
                _row.SetPadding(Pixels(context, 8), 0, Pixels(context, 8), 0);
                bar.SetMinimumHeight(Pixels(context, BarHeight));
                bar.AddView(_row, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Pixels(context, BarHeight)));
            }

            // The bar's own items keep their place and are neither seen nor read.
            for (var i = 0; i < bar.ChildCount; i++)
            {
                if (bar.GetChildAt(i) is { } child && !ReferenceEquals(child, _row))
                {
                    child.Visibility = ViewStates.Invisible;
                }
            }

            _row.RemoveAllViews();
            for (var i = 0; i < _item.Items.Count; i++)
            {
                _row.AddView(Entry(context, bar, _item.Items[i], i));
            }
        }

        /// <summary>One page: its icon, and its word while it is open. A press goes through the bar's own item.</summary>
        private LinearLayout Entry(Context context, BottomNavigationView bar, ShellSection section, int index)
        {
            var open = ReferenceEquals(section, _item.CurrentItem);
            var entry = new LinearLayout(context) { Orientation = global::Android.Widget.Orientation.Horizontal, ContentDescription = section.Title, Clickable = true, Focusable = true, Selected = open };
            entry.SetGravity(GravityFlags.Center);
            var height = Pixels(context, PillHeight);
            entry.LayoutParameters = open
                ? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, height)
                : new LinearLayout.LayoutParams(0, height, 1);
            var ripple = ColorStateList.ValueOf(Ui.Color("Muted", Colors.Gray).WithAlpha(0.25f).ToPlatform());
            var shape = new GradientDrawable();
            shape.SetCornerRadius(height / 2f);
            shape.SetColor((open ? Ui.Color("Primary", Colors.Blue) : Colors.Transparent).ToPlatform());
            var mask = new GradientDrawable();
            mask.SetCornerRadius(height / 2f);
            mask.SetColor(global::Android.Graphics.Color.White);
            entry.Background = new RippleDrawable(ripple, shape, mask);
            var on = Ui.Color("OnPrimary", Colors.White).ToPlatform();
            var icon = new ImageView(context) { ImageTintList = open ? ColorStateList.ValueOf(on) : _others, ImportantForAccessibility = ImportantForAccessibility.No };
            if (section.Icon is FileImageSource { File: { } file } && context.Resources?.GetIdentifier(System.IO.Path.GetFileNameWithoutExtension(file), "drawable", context.PackageName) is > 0 and var id)
            {
                icon.SetImageResource(id);
            }

            entry.AddView(icon, new LinearLayout.LayoutParams(Pixels(context, IconSize), Pixels(context, IconSize)));
            if (open)
            {
                entry.SetPaddingRelative(Pixels(context, 18), 0, Pixels(context, 20), 0);
                var word = new TextView(context) { Text = section.Title, Typeface = Typeface.DefaultBold, ImportantForAccessibility = ImportantForAccessibility.No };
                word.SetTextColor(on);
                word.SetTextSize(ComplexUnitType.Dip, 15 * Math.Min(context.Resources?.Configuration?.FontScale ?? 1, LargestScale));
                word.SetSingleLine(true);
                entry.AddView(word, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginStart = Pixels(context, 10) });
            }

            entry.Click += (_, _) => bar.SelectedItemId = index;
            return entry;
        }

        private static int Pixels(Context context, int size) => (int)Math.Round(size * (context.Resources?.DisplayMetrics?.Density ?? 1));
    }
}
