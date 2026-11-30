using System.IO;
using System.Text.Json;

namespace WindowsNotch.Services;

/// <summary>Someone you message, under the nickname you use for them ("Mama", "Bro", "boss").</summary>
public sealed class Contact
{
    public string Nickname { get; set; } = "";
    /// <summary>Their name as it shows in the chat app's notifications, e.g. "Mukamana Alice".</summary>
    public string Name { get; set; } = "";
    /// <summary>WhatsApp, Instagram, Telegram… (empty = any).</summary>
    public string App { get; set; } = "";
    /// <summary>Instagram username, without @.</summary>
    public string? Instagram { get; set; }
    /// <summary>Phone number with country code (WhatsApp chats open with the message ready).</summary>
    public string? Phone { get; set; }
    /// <summary>Instagram-scoped ID from the official API, learned from their messages.</summary>
    public string? IgId { get; set; }
}

/// <summary>Your nicknames for people, so "tell Mama I'm on my way" reaches the right chat. Kept on this PC only.</summary>
public sealed class ContactBook
{
    public List<Contact> Items { get; private set; } = new();
    private static string FilePath => Path.Combine(App.DataDir, "contacts.json");

    public static ContactBook Load()
    {
        var b = new ContactBook();
        try { if (File.Exists(FilePath)) b.Items = JsonSerializer.Deserialize<List<Contact>>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) { App.Log("contacts: " + ex.Message); }
        return b;
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(Items, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { App.Log("contacts: " + ex.Message); }
    }

    public static string Norm(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s.ToLowerInvariant().Replace("@", ""), @"[^\p{L}\p{N} ]", " ").Trim()
            .Replace("  ", " ");

    /// <summary>Adds or updates a nickname. Returns what was saved, for the AI to say.</summary>
    public string Remember(string nickname, string name, string app, string? instagram, string? phone)
    {
        nickname = nickname.Trim();
        if (nickname.Length == 0) return "A nickname is needed.";
        var c = Items.FirstOrDefault(x => Norm(x.Nickname) == Norm(nickname));
        if (c == null) { c = new Contact { Nickname = nickname }; Items.Add(c); }
        if (name.Trim().Length > 0) c.Name = name.Trim();
        if (app.Trim().Length > 0) c.App = app.Trim();
        if (!string.IsNullOrWhiteSpace(instagram)) c.Instagram = instagram.Trim().TrimStart('@');
        if (!string.IsNullOrWhiteSpace(phone)) c.Phone = new string(phone.Where(ch => char.IsDigit(ch) || ch == '+').ToArray());
        if (c.Name.Length == 0) c.Name = c.Instagram ?? nickname;
        Save();
        return $"Saved: \"{c.Nickname}\" is {c.Name}" + (c.App.Length > 0 ? $" on {c.App}" : "") +
               (c.Instagram != null ? $" (@{c.Instagram})" : "") + (c.Phone != null ? $" ({c.Phone})" : "") + ".";
    }

    public bool Forget(string nickname)
    {
        var n = Items.RemoveAll(x => Norm(x.Nickname) == Norm(nickname) || Norm(x.Name) == Norm(nickname));
        if (n > 0) Save();
        return n > 0;
    }

    /// <summary>Finds who "who" means: a nickname first, then a saved name or Instagram username.</summary>
    public Contact? Find(string who)
    {
        var w = Norm(who);
        if (w.Length == 0) return null;
        return Items.FirstOrDefault(x => Norm(x.Nickname) == w)
            ?? Items.FirstOrDefault(x => Norm(x.Name) == w || (x.Instagram != null && Norm(x.Instagram) == w))
            ?? Items.FirstOrDefault(x => w.Length >= 3 && (Norm(x.Nickname).Contains(w) || Norm(x.Name).Contains(w)));
    }
}
