using Android.App;
using Android.Content.Res;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Vnti.Wallet.App.Pages;
using ContextThemeWrapper = Android.Views.ContextThemeWrapper;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// Android's calendar in the app's light or dark theme (ADR-088). MAUI makes one dialog and keeps it, and takes the theme from the
/// phone's settings and the page together, so after a change between light and dark the two were mixed. Here every opening makes a
/// new dialog with the theme the app shows at that moment.
/// </summary>
internal sealed class ThemedDatePickerHandler : DatePickerHandler
{
    protected override void ConnectHandler(MauiDatePicker platformView)
    {
        base.ConnectHandler(platformView);
        var show = platformView.ShowPicker;
        platformView.ShowPicker = () =>
        {
            // MAUI drops its dialog when the earliest date is set again; DateBox always has one.
            UpdateValue(nameof(IDatePicker.MinimumDate));
            show?.Invoke();
        };
    }

    protected override DatePickerDialog CreateDatePickerDialog(int year, int month, int day)
    {
        var dialog = new DatePickerDialog(PickerTheme.Of(Context), Resource.Style.VntiPickerDialog, (_, chosen) =>
        {
            if (Picker is { } picker)
            {
                picker.Date = chosen.Date;
            }
        }, year, month, day);
        dialog.DismissEvent += (_, _) =>
        {
            if (Picker is { } picker)
            {
                picker.IsOpen = false;
            }
        };
        return dialog;
    }

    // The typed VirtualView throws once the page is gone; a dialog can still close after that.
    private IDatePicker? Picker => ((IElementHandler)this).VirtualView as IDatePicker;
}

/// <summary>Android's clock in the app's light or dark theme. MAUI already makes a new one for every opening.</summary>
internal sealed class ThemedTimePickerHandler : TimePickerHandler
{
    protected override TimePickerDialog CreateTimePickerDialog(int hour, int minute)
    {
        // The app shows times as HH:mm everywhere.
        var dialog = new TimePickerDialog(PickerTheme.Of(Context), Resource.Style.VntiPickerDialog, (_, chosen) =>
        {
            if (Picker is { } picker)
            {
                picker.Time = new TimeSpan(chosen.HourOfDay, chosen.Minute, 0);
            }
        }, hour, minute, is24HourView: true);
        dialog.DismissEvent += (_, _) =>
        {
            if (Picker is { } picker)
            {
                picker.IsOpen = false;
            }
        };
        return dialog;
    }

    private ITimePicker? Picker => ((IElementHandler)this).VirtualView as ITimePicker;
}

internal static class PickerTheme
{
    /// <summary>The page's context with the app's own choice of light or dark, whatever the phone is set to.</summary>
    public static ContextThemeWrapper Of(Android.Content.Context? context)
    {
        var themed = new ContextThemeWrapper(context, Resource.Style.VntiPickerDialog);
        // Font scale 0 keeps the phone's text size; a new Configuration would set it back to 1.
        themed.ApplyOverrideConfiguration(new Configuration { FontScale = 0, UiMode = Ui.IsDark ? UiMode.NightYes : UiMode.NightNo });
        return themed;
    }
}
