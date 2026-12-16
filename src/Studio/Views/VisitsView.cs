using System.Text.Json;
using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Visits" tab: export a buddy as a visit-card file, open cards from friends, manage guests.</summary>
public sealed partial class VisitsView : TabView
{
    public override string Id => "visits";

    public override void Build()
    {
        Clear();
        var col = Col(12);
        AddChild(col);
        col.AddChild(Ui.Heading(T("visits.title"), 20));

        var root = Row(18);
        col.AddChild(root);

        var left = Col(12);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(left);
        left.AddChild(BuildShareCard());
        left.AddChild(BuildWelcomeCard());
        left.AddChild(BuildAboutCard());

        var guests = Col(8);
        guests.CustomMinimumSize = new Vector2(360, 0);
        guests.AddChild(BuildGuests());
        root.AddChild(Expand(Card(guests)));
    }

    // ---- share -------------------------------------------------------------------------

    private Control BuildShareCard()
    {
        var col = Col(8);
        col.AddChild(Ui.Heading(T("visits.shareTitle"), 16));
        var oc = Oc;
        if (oc == null)
        {
            col.AddChild(L(T("visits.selectFirst"), 14, Ui.InkMuted));
            return Card(col);
        }

        col.AddChild(L(T("buddies.level", ("n", oc.Level)) + "  ·  " + oc.Name, 15, Ui.InkStrong));
        col.AddChild(Hint(T("visits.shareHint"), 13));
        var message = new LineEdit { Text = T("visit.message", ("name", oc.Name)), MaxLength = 80 };
        col.AddChild(message);
        col.AddChild(Btn(T("visits.saveCard"), () => PickCardFile(save: true, path => WriteCard(oc, message.Text, path)), primary: true));
        return Card(col);
    }

    private void WriteCard(Oc oc, string message, string path)
    {
        try
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) path += ".json";
            var card = State.ExportVisitCard(oc.Id);
            card.Message = message.Trim(); // the player's note travels with the card
            System.IO.File.WriteAllText(path, JsonSerializer.Serialize(card, SaveIO.Options));
            App.Toast(T("visits.cardSaved"));
            App.Sfx.Play(Sfx.Kind.Click);
        }
        catch (Exception)
        {
            App.Toast(T("visits.saveFailed"));
        }
    }

    // ---- welcome -----------------------------------------------------------------------

    private Control BuildWelcomeCard()
    {
        var col = Col(8);
        col.AddChild(Ui.Heading(T("visits.welcomeTitle"), 16));
        col.AddChild(Hint(T("visits.welcomeHint"), 13));
        col.AddChild(Btn(T("visits.openCard"), () => PickCardFile(save: false, ReadCard)));
        return Card(col);
    }

    private void ReadCard(string path)
    {
        VisitCard? card;
        try
        {
            card = JsonSerializer.Deserialize<VisitCard>(System.IO.File.ReadAllText(path), SaveIO.Options);
            if (card != null)
            {
                card.Slots ??= new Dictionary<Slot, string>();
                card.SlotColors ??= new Dictionary<string, string>();
                card.Traits ??= new Dictionary<Trait, int>();
                card.Colors ??= new OcColors();
            }
        }
        catch (Exception)
        {
            card = null;
        }
        if (card == null)
        {
            App.Toast(T("visits.badFile"));
            return;
        }
        var visit = State.ImportVisitCard(card);
        App.Toast(T("visits.cardOpened", ("name", visit.Card.Name), ("n", Math.Max(1, visit.Duration / 60))));
        App.Sfx.Play(Sfx.Kind.Treat);
    }

    /// <summary>Native file dialog; the dialog frees itself when a file is picked or the user cancels.</summary>
    private void PickCardFile(bool save, Action<string> onFile)
    {
        var dlg = new FileDialog
        {
            FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; Visit card"],
            UseNativeDialog = true,
            Title = T(save ? "visits.saveCard" : "visits.openCard"),
        };
        if (save) dlg.CurrentFile = "visit-card.json";
        // Parented to the studio window so a page rebuild under it cannot close it mid-use.
        App.Studio.AddChild(dlg);
        dlg.FileSelected += path =>
        {
            onFile(path);
            dlg.QueueFree();
        };
        dlg.Canceled += dlg.QueueFree;
        dlg.PopupCentered(new Vector2I(700, 450));
    }

    // ---- guests ------------------------------------------------------------------------

    private Control BuildGuests()
    {
        var col = Col(6);
        col.AddChild(Ui.Heading(T("visits.guestsTitle"), 16));
        var guests = State.Data.Guests;
        if (guests.Count == 0)
        {
            col.AddChild(L(T("visits.guestsEmpty"), 13, Ui.InkMuted));
            return col;
        }
        long now = State.Clock.NowMs;
        for (int i = 0; i < guests.Count; i++)
        {
            var guest = guests[i];
            var card = guest.Card;
            long left = Math.Max(0, (guest.ArrivedAt + guest.Duration * 1000L - now) / 60000);
            var row = Card(GuestRow(guest, left, i));
            col.AddChild(row);
        }
        return col;
    }

    private Control GuestRow(GuestVisit guest, long minutesLeft, int index)
    {
        var card = guest.Card;
        var col = Col(2);
        var nameRow = Row(8);
        var name = L(card.Name, 15, Ui.InkStrong);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nameRow.AddChild(name);
        nameRow.AddChild(L(T("buddies.level", ("n", card.Level)), 13, Ui.Primary));
        col.AddChild(nameRow);
        if (!string.IsNullOrEmpty(card.Message)) col.AddChild(L(card.Message, 12, Ui.InkMuted));
        var foot = Row(8);
        var when = L(T("visits.minutesLeft", ("n", minutesLeft)), 12, Ui.InkMuted);
        when.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(when);
        foot.AddChild(Btn(T("visits.goodbye"), () => State.SendGuestHome(index)));
        col.AddChild(foot);
        return col;
    }

    private Control BuildAboutCard()
    {
        var note = Ui.Muted(T("visits.about"));
        note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return Card(note);
    }
}
