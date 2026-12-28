namespace Koyori.Data;

// koyori-app/task の API(apps/frontend/openapi.json)と iOS 版の Models.swift に合わせた形。使う項目だけを持つ。

public sealed record Tenant(Guid Id, string Name, string? IconEmoji);

public sealed record Project(Guid Id, Guid TenantId, string Key, string Name, string? IconEmoji);

/// プロジェクトごとのステータス。System.Threading.Tasks.TaskStatus と紛れない名前にしてある
public sealed record ProjectStatus(Guid Id, string Name, string Color, int Position, bool IsDefault, bool IsDoneState);

public enum Priority { CriticalFire, Critical, High, Medium, Low, Trivial }

public sealed record Member(Guid Id, string Username);

public sealed record TaskLabel(Guid Id, string Name, string Color);

public sealed record Comment(Guid Id, Member Author, DateTime CreatedAt, string Body);

public sealed record TaskItem(
    Guid Id,
    Guid ProjectId,
    int SeqId,
    string Title,
    string? Description,
    Guid StatusId,
    Priority Priority,
    IReadOnlyList<Member> Assignees,
    IReadOnlyList<TaskLabel> Labels,
    DateOnly? Deadline,
    Member CreatedBy,
    DateTime CreatedAt,
    Guid? ParentTaskId);

public enum DriveFileKind { Image, Video, Audio, Pdf, Office, Other }

/// Drive のファイル。中身は別に取りに行く
public sealed record DriveFile(Guid Id, string Name)
{
    /// 名前の拡張子から決まる、開き方の種類
    public static DriveFileKind KindOf(string name) => System.IO.Path.GetExtension(name).TrimStart('.').ToLowerInvariant() switch
    {
        "png" or "jpg" or "jpeg" or "gif" or "webp" or "bmp" or "heic" or "heif" => DriveFileKind.Image,
        "mp4" or "mov" or "webm" or "m4v" => DriveFileKind.Video,
        "mp3" or "wav" or "m4a" or "ogg" or "caf" or "aac" => DriveFileKind.Audio,
        "pdf" => DriveFileKind.Pdf,
        "docx" or "xlsx" or "pptx" or "doc" or "xls" or "ppt" => DriveFileKind.Office,
        _ => DriveFileKind.Other,
    };
}

/// 一覧や詳細で 1 行を描くのに要るものをまとめたもの(タスク・その所属・いまのステータス)
public sealed record TaskEntry(TaskItem Task, Project Project, ProjectStatus Status)
{
    public string Ref => $"{Project.Key}-{Task.SeqId}";

    /// 今日から締切までの日数。締切が無ければ null
    public int? DueInDays => Task.Deadline is { } day ? day.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber : null;

    public bool IsOverdue => !Status.IsDoneState && DueInDays < 0;
}
