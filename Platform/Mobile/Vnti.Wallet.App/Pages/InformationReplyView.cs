using System.Globalization;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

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
    private readonly List<FormField> _fields = [];
    private readonly Dictionary<string, ReplyFile> _files = [];
    private readonly Dictionary<string, Func<string>> _values = [];

    public InformationReplyView(Page page, HomeApi home, DraftView draft, InformationRequestView request, Func<Task> sent)
    {
        _page = page;
        var documents = request.Documents ?? [];
        var asksMore = documents.Count > 0 || request.Form is not null;
        var answer = new Editor { HeightRequest = 120 };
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
            stack.Children.Add(DocumentField($"rfi-{(i + 1).ToString(CultureInfo.InvariantCulture)}", documents[i]));
        }

        if (request.Form is { } form)
        {
            stack.Children.Add(Ui.SectionTitle(RichContent.Text(form.Name, form.DefaultLanguage, "Form")));
            foreach (var control in form.Layout.Controls())
            {
                stack.Children.Add(Control(form, control));
            }
        }

        var answerField = new FormField("Your answer", answer, required: !asksMore, () => asksMore ? null : FieldRules.Required(answer.Text, "Write your answer."));
        _fields.Add(answerField);
        stack.Children.Add(answerField);
        var send = new Button { Text = "Send answer" };
        send.Clicked += async (_, _) => await Ui.RunAsync(page, send, async () =>
        {
            // What the node would refuse, shown under each field.
            if (!await FormField.CheckAsync(_fields))
            {
                return;
            }

            var text = answer.Text?.Trim();
            var answers = _values.ToDictionary(f => f.Key, f => f.Value());
            await home.RespondAsync(draft.Id, request.Id, string.IsNullOrEmpty(text) ? null : text, answers.Count > 0 ? answers : null, _files.Count > 0 ? [.. _files.Values] : null, CancellationToken.None);
            await sent();
        });
        stack.Children.Add(send);
        Content = Ui.Card(stack);
    }

    private FormField DocumentField(string code, RequestedDocumentView document)
    {
        var state = Ui.Note("Not attached yet · PDF, JPEG or PNG, up to 5 MB");
        var pick = new Button { Text = "Choose file", Style = Ui.Style("SecondaryButton") };
        var photo = new Button { Text = "Take photo", Style = Ui.Style("SecondaryButton"), IsVisible = MediaPicker.Default.IsCaptureSupported };
        var field = new FormField(document.Name, new VerticalStackLayout { Spacing = 4, Children = { state, new HorizontalStackLayout { Spacing = 8, Children = { pick, photo } } } },
            document.Required, () => !document.Required || _files.ContainsKey(code) ? null : "Attach this document.");
        _fields.Add(field);
        pick.Clicked += async (_, _) => await Ui.RunAsync(_page, pick, async () =>
        {
            if (await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = document.Name, FileTypes = FileTypes }) is { } file)
            {
                await AttachAsync(code, file, state, field);
            }
        });
        photo.Clicked += async (_, _) => await Ui.RunAsync(_page, photo, async () =>
        {
            if (await MediaPicker.Default.CapturePhotoAsync() is { } shot)
            {
                await AttachAsync(code, shot, state, field);
            }
        });

        return field;
    }

    private async Task AttachAsync(string code, FileResult file, Label state, FormField field)
    {
        var mediaType = ApplyPage.MediaTypeOf(file);
        if (!Accepted.Contains(mediaType))
        {
            field.Fail("Send a PDF, JPEG or PNG file.");
            return;
        }

        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        var others = _files.Where(f => f.Key != code).Sum(f => (long)f.Value.ContentBase64.Length * 3 / 4);
        if (buffer.Length > MaxFileBytes || others + buffer.Length > MaxTotalBytes)
        {
            field.Fail("Each file may be at most 5 MB, and all files together at most 10 MB.");
            return;
        }

        _files[code] = new ReplyFile(code, file.FileName, mediaType, Convert.ToBase64String(buffer.ToArray()));
        field.Changed();
        state.Text = $"Attached: {file.FileName} ({(buffer.Length / 1024.0).ToString("0", CultureInfo.CurrentCulture)} KB)";
    }

    /// <summary>One form control, rendered as in the apply flow; the answer is the option code, yes/no, or yyyy-mm-dd.</summary>
    private View Control(InformationFormView form, FormControlView control)
    {
        var lang = form.DefaultLanguage;
        var label = RichContent.Text(control.Label, lang, control.Id);
        var hint = RichContent.Text(control.Hint, lang);
        FormField field;
        switch (control.Kind)
        {
            case "heading":
                return hint is { Length: > 0 } ? new VerticalStackLayout { Spacing = 2, Children = { Ui.SectionTitle(label), Ui.Note(hint) } } : Ui.SectionTitle(label);
            case "comboList":
                var options = form.Lookups?.GetValueOrDefault(control.Lookup ?? string.Empty) ?? [];
                var picker = new Picker { Title = "Select" };
                foreach (var option in options)
                {
                    picker.Items.Add(RichContent.Text(option.Label, lang, option.Code));
                }

                _values[control.Id] = () => picker.SelectedIndex >= 0 ? options[picker.SelectedIndex].Code : string.Empty;
                field = FormField.Choice(label, picker, "Select an answer.", control.Required, hint);
                break;
            case "toggle":
                var toggle = new Switch { HorizontalOptions = LayoutOptions.Start };
                _values[control.Id] = () => toggle.IsToggled ? "yes" : "no";
                field = new FormField(label, toggle, control.Required, () => control.Required && !toggle.IsToggled ? "Confirm this to continue." : null, hint);
                break;
            case "textarea":
                var area = new Editor { HeightRequest = 100 };
                _values[control.Id] = () => area.Text?.Trim() ?? string.Empty;
                field = new FormField(label, area, control.Required, () => control.Required ? FieldRules.Required(area.Text, "Fill in this field.") : null, hint);
                break;
            default:
                var isDate = control.Kind == "datepicker";
                var entry = Ui.Field(isDate ? "yyyy-mm-dd" : string.Empty);
                _values[control.Id] = () => entry.Text?.Trim() ?? string.Empty;
                field = FormField.Text(label, entry, v => (control.Required ? FieldRules.Required(v, "Fill in this field.") : null) ?? (isDate ? FieldRules.Date(v) : null), control.Required, hint);
                break;
        }

        _fields.Add(field);
        return field;
    }

    private static FilePickerFileType FileTypes => new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = Accepted,
        [DevicePlatform.iOS] = ["com.adobe.pdf", "public.jpeg", "public.png"],
    });
}
