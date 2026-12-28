using Koyori.Data;
using Koyori.Ui;

namespace Koyori.Screens;

/// <summary>プロジェクトのタスク一覧。ステータスで絞り込める。サブタスクは並べず、親の詳細に出す。</summary>
public sealed class ProjectTasksFragment : TaskListFragment
{
    const string ArgProjectId = "project_id";
    const string ArgProjectName = "project_name";

    Guid projectId;
    Guid? statusFilter;
    bool filtersBuilt;

    public static ProjectTasksFragment Create(Project project)
    {
        var args = new Bundle();
        args.PutString(ArgProjectId, project.Id.ToString());
        args.PutString(ArgProjectName, project.Name);
        return new ProjectTasksFragment { Arguments = args };
    }

    protected override bool ShowStatusName => true;
    protected override Guid? CreateInProject => projectId;

    protected override void OnScreenCreated()
    {
        projectId = Guid.Parse(RequireArguments().GetString(ArgProjectId)!);
        SetTitle(RequireArguments().GetString(ArgProjectName) ?? string.Empty);
        filtersBuilt = false;
    }

    protected override async Task<IReadOnlyList<TaskEntry>> LoadAsync()
    {
        var statuses = Store.GetStatusesAsync(projectId);
        var tasks = Store.GetProjectTasksAsync(projectId);
        await Task.WhenAll(statuses, tasks);
        if (View is not null && !filtersBuilt) BuildFilters(statuses.Result);
        return tasks.Result;
    }

    /// 「すべて」のあとに、ステータスを並び順どおりに出す
    void BuildFilters(IReadOnlyList<ProjectStatus> statuses)
    {
        filtersBuilt = true;
        var context = RequireContext();
        ClearFilters();
        AddFilter(GetString(Resource.String.tab_all), null, statusFilter is null, () => Select(null));
        foreach (var status in statuses.OrderBy(s => s.Position))
        {
            AddFilter(status.Name, TaskViews.StatusDrawable(context, status, 18), statusFilter == status.Id, () => Select(status.Id));
        }
    }

    void Select(Guid? statusId)
    {
        if (statusFilter == statusId) return;
        statusFilter = statusId;
        Render();
    }

    protected override int EmptyMessage =>
        statusFilter is null ? Resource.String.empty_project : Resource.String.empty_project_filtered;

    protected override IReadOnlyList<ListRow> BuildRows(IReadOnlyList<TaskEntry> tasks)
    {
        var shown = tasks.Where(entry => statusFilter is null || entry.Status.Id == statusFilter).ToArray();
        var rows = new List<ListRow> { new CountRow(shown.Length) };
        rows.AddRange(shown.Select((entry, index) => new TaskRow(entry, index, shown.Length)));
        return rows;
    }
}
