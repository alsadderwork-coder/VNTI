using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// O37: the answer to a destination's information request: the question, a text answer, a file (chosen or
/// photographed) for each document asked for, and the fields of the form asked for. The node checks the answer again;
/// the limits here only save the traveller a refused upload.
/// </summary>
public sealed class InformationReplyView : ContentView
{
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const long MaxTotalBytes = 10 * 1024 * 1024;
    private static readonly string[] Accepted = ["application/pdf", "image/jpeg", "image/png"];

    private readonly Page _page;
    private readonly InformationRequestView _request;
    private readonly Dictionary<string, ReplyFile> _files = [];
    private readonly Dictionary<string, (FormControlView Control, Func<string> Value)> _fields = [];

    public InformationReplyView(Page page, HomeApi home, DraftView draft, InformationRequestView request, Func<Task> sent)
    {
        _page = page;
        _request = request;
        var documents = request.Documents ?? [];
        var asksMore = documents.Count > 0 || request.Form is not null;
        var answer = new Editor { Placeholder = asksMore ? "Your answer (optional)" : "Your answer", HeightRequest = 120 };
        var stack = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                Ui.SectionTitle("The destination asks"),
                new Label { Text = request.Question },
                Ui.Note($"Answer by {request.RespondBy.LocalDateTime.ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture)}"),
            },
        };

        for (var i = 0; i < documents.Count; i++)
        {
            stack.Children.Add(DocumentRow($"rfi-{(i + 1).ToString(CultureInfo.InvariantCulture)}", documents[i]));
        }

        if (request.Form is { } form)
        {
            stack.Children.Add(Ui.SectionTitle(RichContent.Text(form.Name, form.DefaultLanguage, "Form")));
            foreach (var control in form.Layout.Controls())
            {
                stack.Children.Add(Control(form, control));
            }
        }

        stack.Children.Add(answer);
        var send = new Button { Text = "Send answer" };
        send.Clicked += async (_, _) => await Ui.RunAsync(page, send, async () =>
        {
            var text = answer.Text?.Trim();
            if (Missing(text, asksMore) is { } problem)
            {
                await page.DisplayAlertAsync("Answer incomplete", problem, "OK");
                return;
            }

            var answers = _fields.ToDictionary(f => f.Key, f => f.Value.Value());
            await home.RespondAsync(draft.Id, request.Id, string.IsNullOrEmpty(text) ? null : text, answers.Count > 0 ? answers : null, _files.Count > 0 ? [.. _files.Values] : null, CancellationToken.None);
            await sent();
        });
        stack.Children.Add(send);
        Content = Ui.Card(stack);
    }

    /// <summary>What still has to be filled in, as the node would refuse it; null when the answer can be sent.</summary>
    private string? Missing(string? text, bool asksMore)
    {
        if (!asksMore && string.IsNullOrEmpty(text))
        {
            return "Write your answer.";
        }

        var documents = _request.Documents ?? [];
        for (var i = 0; i < documents.Count; i++)
        {
            if (documents[i].Required && !_files.ContainsKey($"rfi-{(i + 1).ToString(CultureInfo.InvariantCulture)}"))
            {
                return $"Attach \"{documents[i].Name}\".";
            }
        }

        if (_fields.Values.FirstOrDefault(f => f.Control.Required && (string.IsNullOrEmpty(f.Value()) || (f.Control.Kind == "toggle" && f.Value() != "yes"))) is { Control: { } control } && _request.Form is { } form)
        {
            return $"Fill in \"{RichContent.Text(control.Label, form.DefaultLanguage, control.Id)}\".";
        }

        return null;
    }

    private View DocumentRow(string code, RequestedDocumentView document)
    {
        var state = Ui.Note("Not attached yet · PDF, JPEG or PNG, up to 5 MB");
        var pick = new Button { Text = "Choose file", Style = Ui.Style("SecondaryButton") };
        var photo = new Button { Text = "Take photo", Style = Ui.Style("SecondaryButton"), IsVisible = MediaPicker.Default.IsCaptureSupported };
        pick.Clicked += async (_, _) => await Ui.RunAsync(_page, pick, async () =>
        {
            if (await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = document.Name, FileTypes = FileTypes }) is { } file)
            {
                await AttachAsync(code, file, state);
            }
        });
        photo.Clicked += async (_, _) => await Ui.RunAsync(_page, photo, async () =>
        {
            if (await MediaPicker.Default.CapturePhotoAsync() is { } shot)
            {
                await AttachAsync(code, shot, state);
            }
        });

        return new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = document.Name + (document.Required ? string.Empty : " (optional)"), FontAttributes = FontAttributes.Bold },
                state,
                new HorizontalStackLayout { Spacing = 8, Children = { pick, photo } },
            },
        };
    }

    private async Task AttachAsync(string code, FileResult file, Label state)
    {
        var mediaType = ApplyPage.MediaTypeOf(file);
        if (!Accepted.Contains(mediaType))
        {
            await _page.DisplayAlertAsync("File not accepted", "Send a PDF, JPEG or PNG file.", "OK");
            return;
        }

        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        var others = _files.Where(f => f.Key != code).Sum(f => (long)f.Value.ContentBase64.Length * 3 / 4);
        if (buffer.Length > MaxFileBytes || others + buffer.Length > MaxTotalBytes)
        {
            await _page.DisplayAlertAsync("File too large", "Each file may be at most 5 MB, and all files together at most 10 MB.", "OK");
            return;
        }

        _files[code] = new ReplyFile(code, file.FileName, mediaType, Convert.ToBase64String(buffer.ToArray()));
        state.Text = $"Attached: {file.FileName} ({(buffer.Length / 1024.0).ToString("0", CultureInfo.CurrentCulture)} KB)";
    }

    /// <summary>One form control, rendered as in the apply flow; the answer is the option code, yes/no, or yyyy-mm-dd.</summary>
    private View Control(InformationFormView form, FormControlView control)
    {
        var lang = form.DefaultLanguage;
        var label = RichContent.Text(control.Label, lang, control.Id) + (control.Required || control.Kind == "heading" ? string.Empty : " (optional)");
        View input;
        switch (control.Kind)
        {
            case "heading":
                return Ui.SectionTitle(label);
            case "comboList":
                var options = form.Lookups?.GetValueOrDefault(control.Lookup ?? string.Empty) ?? [];
                var picker = new Picker { Title = label };
                foreach (var option in options)
                {
                    picker.Items.Add(RichContent.Text(option.Label, lang, option.Code));
                }

                _fields[control.Id] = (control, () => picker.SelectedIndex >= 0 ? options[picker.SelectedIndex].Code : string.Empty);
                input = picker;
                break;
            case "toggle":
                var toggle = new Switch();
                _fields[control.Id] = (control, () => toggle.IsToggled ? "yes" : "no");
                input = new HorizontalStackLayout { Spacing = 8, Children = { toggle, new Label { Text = label, VerticalOptions = LayoutOptions.Center } } };
                break;
            case "textarea":
                var area = new Editor { Placeholder = label, HeightRequest = 100 };
                _fields[control.Id] = (control, () => area.Text?.Trim() ?? string.Empty);
                input = area;
                break;
            default:
                var entry = Ui.Field(label + (control.Kind == "datepicker" ? " (yyyy-mm-dd)" : string.Empty));
                _fields[control.Id] = (control, () => entry.Text?.Trim() ?? string.Empty);
                input = entry;
                break;
        }

        return RichContent.Text(control.Hint, lang) is { Length: > 0 } hint
            ? new VerticalStackLayout { Spacing = 2, Children = { input, Ui.Note(hint) } }
            : input;
    }

    private static FilePickerFileType FileTypes => new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = Accepted,
        [DevicePlatform.iOS] = ["com.adobe.pdf", "public.jpeg", "public.png"],
    });
}
