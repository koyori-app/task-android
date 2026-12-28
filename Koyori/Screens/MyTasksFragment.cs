using Koyori.Data;
using Koyori.Ui;

namespace Koyori.Screens;

/// <summary>My Tasks: 自分が担当のタスクを、全プロジェクトから集めて出す。Web 版の my-tasks と同じ画面。</summary>
public sealed class MyTasksFragment : TaskListFragment
{
    enum Tab { Today, Week, NoDueDate, Overdue, All }

    // Web のタブと同じ並びと表記
    static readonly (Tab Tab, int Label)[] Tabs =
    [
        (Tab.Today, Resource.String.tab_today),
        (Tab.Week, Resource.String.tab_week),
        (Tab.NoDueDate, Resource.String.tab_no_due_date),
        (Tab.Overdue, Resource.String.tab_overdue),
        (Tab.All, Resource.String.tab_all),
    ];

    Tab active = Tab.Today;

    protected override bool ShowStatusName => false;

    protected override void OnScreenCreated()
    {
        SetTitle(GetString(Resource.String.my_tasks));
        foreach (var (tab, label) in Tabs)
        {
            AddFilter(GetString(label), null, tab == active, () =>
            {
                if (active == tab) return;
                active = tab;
                Render();
            });
        }
    }

    protected override Task<IReadOnlyList<TaskEntry>> LoadAsync() => Store.GetMyTasksAsync();

    /// 今日・今週・期限超過は完了済みを数えない(Web と同じ)
    bool Matches(TaskEntry entry) => active switch
    {
        Tab.Today => !entry.Status.IsDoneState && entry.DueInDays == 0,
        Tab.Week => !entry.Status.IsDoneState && entry.DueInDays is >= 0 and < 7,
        Tab.Overdue => !entry.Status.IsDoneState && entry.DueInDays < 0,
        Tab.NoDueDate => entry.DueInDays is null,
        _ => true,
    };

    protected override int EmptyMessage => active switch
    {
        Tab.Today => Resource.String.empty_today,
        Tab.Week => Resource.String.empty_week,
        Tab.Overdue => Resource.String.empty_overdue,
        Tab.NoDueDate => Resource.String.empty_no_due_date,
        _ => Resource.String.empty_all,
    };

    /// 件数の行のあと、プロジェクトごとに名前と件数の見出しを付けて並べる
    protected override IReadOnlyList<ListRow> BuildRows(IReadOnlyList<TaskEntry> tasks)
    {
        var shown = tasks.Where(Matches).ToArray();
        var rows = new List<ListRow> { new CountRow(shown.Length) };
        foreach (var project in shown.GroupBy(entry => entry.Project))
        {
            var group = project.ToArray();
            rows.Add(new GroupRow(project.Key.Name, group.Length));
            rows.AddRange(group.Select((entry, index) => new TaskRow(entry, index, group.Length)));
        }
        return rows;
    }
}
