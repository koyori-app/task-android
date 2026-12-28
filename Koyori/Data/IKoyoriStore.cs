namespace Koyori.Data;

/// <summary>
/// 画面がデータを読む・書く窓口。いまは <see cref="MockStore"/> が仮データを返す。
/// API クライアントができたら、この形のまま差し替える。
/// </summary>
public interface IKoyoriStore
{
    /// タスクが作られた・変わったときに呼ばれる。一覧はこれを受けて読み直す
    event Action? Changed;

    Member Me { get; }

    Task<IReadOnlyList<Tenant>> GetTenantsAsync();
    Task<IReadOnlyList<Project>> GetProjectsAsync();
    Task<Project?> GetProjectAsync(Guid projectId);
    Task<IReadOnlyList<ProjectStatus>> GetStatusesAsync(Guid projectId);

    /// 自分が担当のタスク(全プロジェクト)
    Task<IReadOnlyList<TaskEntry>> GetMyTasksAsync();

    /// プロジェクトのタスク。親のいるタスク(サブタスク)は含めない
    Task<IReadOnlyList<TaskEntry>> GetProjectTasksAsync(Guid projectId);

    Task<TaskEntry?> GetTaskAsync(Guid taskId);

    /// 本文中の `KEY-N` からタスクを引く
    Task<TaskEntry?> FindTaskAsync(string projectKey, int seqId);

    /// 説明とコメントのメンションの対応表(利用者 ID から状態と名前を引く)。API が返す JSON のまま持つ
    Task<string?> GetMentionsJsonAsync(Guid taskId);

    Task<IReadOnlyList<TaskEntry>> GetSubtasksAsync(Guid taskId);
    Task<IReadOnlyList<Comment>> GetCommentsAsync(Guid taskId);

    /// Drive のファイルの名前など。見つからなければ null
    Task<DriveFile?> GetDriveFileAsync(Guid fileId);

    /// Drive のファイルの中身を端末に置き、その場所を返す。取れなければ null
    Task<string?> DownloadDriveFileAsync(Guid fileId);

    Task<TaskEntry> CreateTaskAsync(Guid projectId, string title);
    Task<TaskEntry> UpdateStatusAsync(Guid taskId, Guid statusId);
    Task<TaskEntry> UpdatePriorityAsync(Guid taskId, Priority priority);
    Task<TaskEntry> UpdateDescriptionAsync(Guid taskId, string description);
    Task<Comment> AddCommentAsync(Guid taskId, string body);
}

public static class Services
{
    /// アプリ全体で 1 つ。画面の作り直し(テーマの切り替えなど)をまたいで中身を保つ
    public static IKoyoriStore Store { get; } = new MockStore();
}
