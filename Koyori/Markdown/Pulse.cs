using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Koyori.Markdown;

// Pulse(koyori-app/pulse)が返す文書ツリー。形は Pulse の SPEC.md の「文書ツリー」と同じ。

public abstract record MdBlock;
public sealed record MdParagraph(IReadOnlyList<MdInline> Content) : MdBlock;
public sealed record MdHeading(int Level, IReadOnlyList<MdInline> Content) : MdBlock;
public sealed record MdCode(string? Lang, string Code) : MdBlock;
public sealed record MdQuote(IReadOnlyList<MdBlock> Blocks) : MdBlock;
/// Kind は note / tip / important / warning / caution
public sealed record MdAlert(string Kind, IReadOnlyList<MdBlock> Blocks) : MdBlock;
/// Provider は youtube / vimeo / x / figma / google_maps / spotify / codepen
public sealed record MdEmbed(string Provider, string Url) : MdBlock;
public sealed record MdList(bool Ordered, int? Start, IReadOnlyList<MdListItem> Items) : MdBlock;
public sealed record MdTable(
    IReadOnlyList<string> Align, IReadOnlyList<IReadOnlyList<MdInline>> Head,
    IReadOnlyList<IReadOnlyList<IReadOnlyList<MdInline>>> Rows) : MdBlock;
public sealed record MdRule : MdBlock;

/// CheckOffset は、元の本文の UTF-8 でのバイト位置
public sealed record MdListItem(bool? Checked, int? CheckOffset, IReadOnlyList<MdBlock> Blocks);

public abstract record MdInline;
public sealed record MdText(string Text, bool Bold, bool Italic, bool Strike, bool Code, MdLink? Link) : MdInline;
public sealed record MdMention(string UserId, string Status, string? Name) : MdInline;
/// Drive のファイルなら DriveFileId と MediaKind(image / video / audio)が入る
public sealed record MdImage(string Url, string Alt, string? DriveFileId, string? MediaKind) : MdInline;

public abstract record MdLink;
public sealed record MdUrlLink(string Url) : MdLink;
public sealed record MdTaskLink(string Key, string Number) : MdLink;
public sealed record MdDriveLink(string FileId) : MdLink;

/// <summary>
/// 本文(Koyori の Markdown)を文書ツリーにする。解釈は Rust のライブラリ Pulse が行い、ここはその呼び出しと結果の読み取りだけを持つ。
/// </summary>
public static class Pulse
{
    const string Library = "koyori_pulse_core";

    [DllImport(Library)]
    static extern IntPtr pulse_parse(byte[] source, nuint sourceLen, byte[]? mentionsJson, nuint mentionsLen);

    [DllImport(Library)]
    static extern void pulse_free(IntPtr json);

    /// <param name="source">本文</param>
    /// <param name="mentionsJson">API が返すメンションの対応表(JSON)。無ければ null</param>
    public static IReadOnlyList<MdBlock> Parse(string source, string? mentionsJson = null)
    {
        try
        {
            var sourceBytes = Encoding.UTF8.GetBytes(source);
            var mentionBytes = mentionsJson is null ? null : Encoding.UTF8.GetBytes(mentionsJson);
            var pointer = pulse_parse(sourceBytes, (nuint)sourceBytes.Length, mentionBytes, (nuint)(mentionBytes?.Length ?? 0));
            if (pointer == IntPtr.Zero) return PlainText(source);
            try
            {
                using var json = JsonDocument.Parse(Marshal.PtrToStringUTF8(pointer)!);
                return Blocks(json.RootElement.GetProperty("blocks"));
            }
            finally
            {
                pulse_free(pointer);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or JsonException or KeyNotFoundException)
        {
            // ライブラリが同梱されていない・形が合わないときは、本文を素の文字で出す
            return PlainText(source);
        }
    }

    static IReadOnlyList<MdBlock> PlainText(string source) =>
        [new MdParagraph([new MdText(source, false, false, false, false, null)])];

    // 型を使った自動の読み取りは、トリミング(TrimMode full)で壊れるので使わない。要素を手で読む

    static List<MdBlock> Blocks(JsonElement array) => array.EnumerateArray().Select(Block).ToList();

    static MdBlock Block(JsonElement e) => e.GetProperty("type").GetString() switch
    {
        "paragraph" => new MdParagraph(Inlines(e.GetProperty("content"))),
        "heading" => new MdHeading(e.GetProperty("level").GetInt32(), Inlines(e.GetProperty("content"))),
        "code" => new MdCode(OptionalString(e, "lang"), e.GetProperty("code").GetString() ?? string.Empty),
        "quote" => new MdQuote(Blocks(e.GetProperty("blocks"))),
        "alert" => new MdAlert(e.GetProperty("kind").GetString() ?? "note", Blocks(e.GetProperty("blocks"))),
        "embed" => new MdEmbed(e.GetProperty("provider").GetString() ?? string.Empty, e.GetProperty("url").GetString() ?? string.Empty),
        "list" => new MdList(
            e.GetProperty("ordered").GetBoolean(), OptionalInt(e, "start"),
            e.GetProperty("items").EnumerateArray().Select(item => new MdListItem(
                item.GetProperty("checked").ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null },
                OptionalInt(item, "check_offset"), Blocks(item.GetProperty("blocks")))).ToList()),
        "table" => new MdTable(
            e.GetProperty("align").EnumerateArray().Select(a => a.GetString() ?? "none").ToList(),
            Cells(e.GetProperty("head")),
            e.GetProperty("rows").EnumerateArray().Select(Cells).ToList()),
        "rule" => new MdRule(),
        // 知らない種類のブロックは、空の段落にして落とさない(Pulse が先に新しくなった場合)
        _ => new MdParagraph([]),
    };

    static IReadOnlyList<IReadOnlyList<MdInline>> Cells(JsonElement row) =>
        row.EnumerateArray().Select(cell => (IReadOnlyList<MdInline>)Inlines(cell)).ToList();

    static List<MdInline> Inlines(JsonElement array) => array.EnumerateArray().Select(Inline).ToList();

    static MdInline Inline(JsonElement e) => e.GetProperty("type").GetString() switch
    {
        "mention" => new MdMention(
            e.GetProperty("user_id").GetString() ?? string.Empty, e.GetProperty("status").GetString() ?? "unknown", OptionalString(e, "name")),
        "image" => new MdImage(
            e.GetProperty("url").GetString() ?? string.Empty, e.GetProperty("alt").GetString() ?? string.Empty,
            e.TryGetProperty("drive", out var drive) ? OptionalString(drive, "file_id") : null,
            e.TryGetProperty("drive", out var media) ? OptionalString(media, "kind") : null),
        "text" => new MdText(
            e.GetProperty("text").GetString() ?? string.Empty,
            Flag(e, "bold"), Flag(e, "italic"), Flag(e, "strike"), Flag(e, "code"),
            e.TryGetProperty("link", out var link) ? Link(link) : null),
        _ => new MdText(string.Empty, false, false, false, false, null),
    };

    static MdLink? Link(JsonElement e) => e.GetProperty("type").GetString() switch
    {
        "url" => new MdUrlLink(e.GetProperty("url").GetString() ?? string.Empty),
        "task" => new MdTaskLink(e.GetProperty("key").GetString() ?? string.Empty, e.GetProperty("number").GetString() ?? string.Empty),
        "drive_file" => new MdDriveLink(e.GetProperty("file_id").GetString() ?? string.Empty),
        _ => null,
    };

    // false のときは項目ごと省かれている
    static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    static string? OptionalString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static int? OptionalInt(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    /// チェックリストの印を書き換えた本文を返す。位置は UTF-8 のバイト位置なので、バイト列の上で書き換える
    public static string ToggleCheck(string source, int checkOffset, bool isChecked)
    {
        var bytes = Encoding.UTF8.GetBytes(source);
        if (checkOffset < 0 || checkOffset >= bytes.Length) return source;
        bytes[checkOffset] = isChecked ? (byte)'x' : (byte)' ';
        return Encoding.UTF8.GetString(bytes);
    }
}
