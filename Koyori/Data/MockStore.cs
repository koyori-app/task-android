namespace Koyori.Data;

/// <summary>
/// 仮データ。端末の中だけで持ち、アプリを終えると元に戻る。
/// 通信の待ちに見立てて少し遅らせて返すので、読み込み中の表示も確かめられる。
/// </summary>
public sealed class MockStore : IKoyoriStore
{
    static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(350);

    readonly List<Tenant> tenants = [];
    readonly List<Project> projects = [];
    readonly Dictionary<Guid, List<ProjectStatus>> statuses = [];
    readonly List<TaskItem> tasks = [];
    readonly Dictionary<Guid, List<Comment>> comments = [];
    readonly List<Member> members = [];
    readonly List<DriveFile> files =
    [
        new(Guid.Parse("0123abcd-0123-4abc-8def-0123456789ab"), "API 仕様.pdf"),
        new(Guid.Parse("0123abcd-0123-4abc-8def-0123456789ac"), "画面の録画.mp4"),
        new(Guid.Parse("0123abcd-0123-4abc-8def-0123456789ad"), "構成図.png"),
        new(Guid.Parse("0123abcd-0123-4abc-8def-0123456789ae"), "打ち合わせメモ.wav"),
        new(Guid.Parse("0123abcd-0123-4abc-8def-0123456789af"), "見積もり.xlsx"),
    ];

    public event Action? Changed;

    public Member Me { get; } = new(Guid.NewGuid(), "aoi");

    public MockStore()
    {
        var ren = new Member(Guid.NewGuid(), "ren");
        var mio = new Member(Guid.NewGuid(), "mio");
        members.AddRange([Me, ren, mio]);
        var backend = new TaskLabel(Guid.NewGuid(), "backend", "#3B82F6");
        var docs = new TaskLabel(Guid.NewGuid(), "docs", "#10B981");
        var bug = new TaskLabel(Guid.NewGuid(), "bug", "#EF4444");
        var design = new TaskLabel(Guid.NewGuid(), "design", "#A855F7");

        var team = AddTenant("Koyori", "🧵");
        var personal = AddTenant("個人", null);
        var task = AddProject(team, "TASK", "Koyori Task", null);
        var ui = AddProject(team, "UI", "Koyori UI", "🎨");
        var home = AddProject(personal, "HOME", "家のこと", "🏠");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var release = Add(task, 128, "リリースノートの下書き", 1, Priority.High, today, [Me], [docs],
            $"""
            次のリリースで**利用者に見える変更**をまとめる。
            書式は前回(TASK-119)に合わせる。<@{ren.Id}> に確認を頼む。

            ## やること

            - [x] 変更点を一覧から拾う
            - [ ] スクリーンショットを撮り直す
            - [ ] `CHANGELOG.md` に反映する

            | 区分 | 件数 |
            | :-- | --: |
            | 追加 | 4 |
            | 修正 | 7 |

            > 既知の問題は別の節に分ける。

            ```sh
            pnpm changelog
            ```
            """);
        Add(task, 131, "API 仕様のレビュー", 2, Priority.Medium, today.AddDays(2), [Me, ren], [backend, docs],
            """
            タスクの一括更新 API の仕様を読み、400 と 409 の条件を確かめる。

            > [!WARNING]
            > 409 は、直列化のやり直しを使い切ったときにも返る。

            > [!TIP]
            > 先に `openapi.json` を見ると早い。

            仕様の説明の録画:

            https://youtu.be/abcdefghijk

            資料は [API 仕様.pdf](/v1/drive/files/0123abcd-0123-4abc-8def-0123456789ab/content) にある。
            ![画面の録画.mp4](/v1/drive/files/0123abcd-0123-4abc-8def-0123456789ac/content)

            ![構成図.png](/v1/drive/files/0123abcd-0123-4abc-8def-0123456789ad/content)

            打ち合わせの録音は [打ち合わせメモ.wav](/v1/drive/files/0123abcd-0123-4abc-8def-0123456789ae/content)、
            見積もりは [見積もり.xlsx](/v1/drive/files/0123abcd-0123-4abc-8def-0123456789af/content)。
            """);
        Add(task, 125, "ログイン画面のエラー表示を直す", 0, Priority.Critical, today.AddDays(-3), [Me, mio], [bug],
            "承認を取り消したあとに戻ると、エラーの文が出ないまま止まる。");
        Add(task, 134, "週次ミーティングの議題をまとめる", 0, Priority.Low, null, [ren], []);
        Add(task, 119, "通知の既読化をまとめて行えるようにする", 3, Priority.Medium, today.AddDays(-12), [mio], [backend]);
        Add(task, 129, "変更点を一覧から拾う", 3, Priority.Medium, null, [Me], [], parent: release);
        Add(task, 130, "スクリーンショットを撮り直す", 0, Priority.Low, today.AddDays(1), [Me], [], parent: release);

        Add(ui, 42, "ボタンを押したときの色を見直す", 0, Priority.Low, today.AddDays(5), [Me], [design]);
        Add(ui, 37, "アイコンを差し替える", 3, Priority.Medium, today.AddDays(-10), [Me], [design]);
        Add(ui, 44, "Tabs の件数表示を足す", 1, Priority.High, today.AddDays(4), [ren], [design]);

        Add(home, 3, "粗大ごみの回収を申し込む", 0, Priority.Trivial, today.AddDays(9), [Me], []);

        comments[release.Id] =
        [
            new(Guid.NewGuid(), ren, DateTime.Now.AddHours(-26), "前回の書式に合わせてください。見出しは次の 3 つです。\n\n1. 追加\n2. 修正\n3. 既知の問題\n\nTASK-131 が終わってからで構いません。"),
            new(Guid.NewGuid(), Me, DateTime.Now.AddHours(-3), "了解です。今日中に下書きを出します。"),
        ];
    }

    Tenant AddTenant(string name, string? emoji)
    {
        var tenant = new Tenant(Guid.NewGuid(), name, emoji);
        tenants.Add(tenant);
        return tenant;
    }

    Project AddProject(Tenant tenant, string key, string name, string? emoji)
    {
        var project = new Project(Guid.NewGuid(), tenant.Id, key, name, emoji);
        projects.Add(project);
        statuses[project.Id] =
        [
            new(Guid.NewGuid(), "未着手", "#9CA3AF", 0, true, false),
            new(Guid.NewGuid(), "進行中", "#3B82F6", 1, false, false),
            new(Guid.NewGuid(), "レビュー", "#A855F7", 2, false, false),
            new(Guid.NewGuid(), "完了", "#22C55E", 3, false, true),
        ];
        return project;
    }

    TaskItem Add(
        Project project, int seq, string title, int status, Priority priority, DateOnly? deadline,
        Member[] assignees, TaskLabel[] labels, string? description = null, TaskItem? parent = null)
    {
        var item = new TaskItem(
            Guid.NewGuid(), project.Id, seq, title, description, statuses[project.Id][status].Id, priority,
            assignees, labels, deadline, Me, DateTime.Now.AddDays(-seq % 9 - 1), parent?.Id);
        tasks.Add(item);
        return item;
    }

    TaskEntry Entry(TaskItem task)
    {
        var project = projects.First(p => p.Id == task.ProjectId);
        return new TaskEntry(task, project, statuses[project.Id].First(s => s.Id == task.StatusId));
    }

    static async Task<T> Later<T>(Func<T> read)
    {
        await Task.Delay(Latency);
        return read();
    }

    public Task<IReadOnlyList<Tenant>> GetTenantsAsync() => Later<IReadOnlyList<Tenant>>(() => tenants.ToArray());

    public Task<IReadOnlyList<Project>> GetProjectsAsync() => Later<IReadOnlyList<Project>>(() => projects.ToArray());

    public Task<Project?> GetProjectAsync(Guid projectId) => Later(() => projects.FirstOrDefault(p => p.Id == projectId));

    public Task<IReadOnlyList<ProjectStatus>> GetStatusesAsync(Guid projectId) =>
        Later<IReadOnlyList<ProjectStatus>>(() => statuses.TryGetValue(projectId, out var list) ? list.ToArray() : []);

    public Task<IReadOnlyList<TaskEntry>> GetMyTasksAsync() => Later<IReadOnlyList<TaskEntry>>(() =>
        tasks.Where(t => t.Assignees.Contains(Me)).Select(Entry).ToArray());

    public Task<IReadOnlyList<TaskEntry>> GetProjectTasksAsync(Guid projectId) => Later<IReadOnlyList<TaskEntry>>(() =>
        tasks.Where(t => t.ProjectId == projectId && t.ParentTaskId is null)
            .OrderByDescending(t => t.CreatedAt).Select(Entry).ToArray());

    public Task<TaskEntry?> GetTaskAsync(Guid taskId) => Later(() =>
        tasks.FirstOrDefault(t => t.Id == taskId) is { } task ? Entry(task) : null);

    public Task<TaskEntry?> FindTaskAsync(string projectKey, int seqId) => Later(() =>
        tasks.FirstOrDefault(t => t.SeqId == seqId && projects.Any(p => p.Id == t.ProjectId && p.Key == projectKey)) is { } task ? Entry(task) : null);

    /// 仮データでは、全員をプロジェクトのメンバーとして返す
    public Task<string?> GetMentionsJsonAsync(Guid taskId) => Later<string?>(() =>
        "{" + string.Join(",", members.Select(m => $"\"{m.Id}\":{{\"status\":\"member\",\"name\":\"{m.Username}\"}}")) + "}");

    public Task<IReadOnlyList<TaskEntry>> GetSubtasksAsync(Guid taskId) => Later<IReadOnlyList<TaskEntry>>(() =>
        tasks.Where(t => t.ParentTaskId == taskId).OrderBy(t => t.SeqId).Select(Entry).ToArray());

    public Task<IReadOnlyList<Comment>> GetCommentsAsync(Guid taskId) => Later<IReadOnlyList<Comment>>(() =>
        comments.TryGetValue(taskId, out var list) ? list.ToArray() : []);

    public Task<DriveFile?> GetDriveFileAsync(Guid fileId) => Later(() => files.FirstOrDefault(f => f.Id == fileId));

    public async Task<string?> DownloadDriveFileAsync(Guid fileId)
    {
        await Task.Delay(Latency);
        var file = files.FirstOrDefault(f => f.Id == fileId);
        // 作るのに少しかかるので、画面を止めないよう別のスレッドで作る
        return file is null ? null : await Task.Run(() => MockDriveFiles.Materialize(file));
    }

    public async Task<TaskEntry> CreateTaskAsync(Guid projectId, string title)
    {
        await Task.Delay(Latency);
        var project = projects.First(p => p.Id == projectId);
        var list = statuses[projectId];
        var seq = tasks.Where(t => t.ProjectId == projectId).Select(t => t.SeqId).DefaultIfEmpty(0).Max() + 1;
        var item = new TaskItem(
            Guid.NewGuid(), projectId, seq, title, null, (list.FirstOrDefault(s => s.IsDefault) ?? list[0]).Id,
            Priority.Medium, [Me], [], null, Me, DateTime.Now, null);
        tasks.Add(item);
        Changed?.Invoke();
        return Entry(item);
    }

    public Task<TaskEntry> UpdateStatusAsync(Guid taskId, Guid statusId) =>
        Update(taskId, task => task with { StatusId = statusId });

    public Task<TaskEntry> UpdatePriorityAsync(Guid taskId, Priority priority) =>
        Update(taskId, task => task with { Priority = priority });

    public Task<TaskEntry> UpdateDescriptionAsync(Guid taskId, string description) =>
        Update(taskId, task => task with { Description = description });

    async Task<TaskEntry> Update(Guid taskId, Func<TaskItem, TaskItem> change)
    {
        await Task.Delay(Latency);
        var index = tasks.FindIndex(t => t.Id == taskId);
        tasks[index] = change(tasks[index]);
        Changed?.Invoke();
        return Entry(tasks[index]);
    }

    public async Task<Comment> AddCommentAsync(Guid taskId, string body)
    {
        await Task.Delay(Latency);
        var comment = new Comment(Guid.NewGuid(), Me, DateTime.Now, body);
        if (!comments.TryGetValue(taskId, out var list)) comments[taskId] = list = [];
        list.Add(comment);
        return comment;
    }
}
