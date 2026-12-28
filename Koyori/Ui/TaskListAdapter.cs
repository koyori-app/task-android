using Android.Views;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.ListItem;
using Koyori.Data;

namespace Koyori.Ui;

public abstract record ListRow;

/// 「N件」の行
public sealed record CountRow(int Count) : ListRow;

/// まとまりの見出し(プロジェクト名と件数)
public sealed record GroupRow(string Name, int Count) : ListRow;

/// タスクの行。Index と GroupSize は、まとまりの最初と最後の角を丸めるのに使う
public sealed record TaskRow(TaskEntry Entry, int Index, int GroupSize) : ListRow;

/// <summary>タスク一覧の中身。件数・まとまりの見出し・タスクの 3 種類の行を並べる。</summary>
public sealed class TaskListAdapter(bool showStatusName, Action<TaskEntry> onOpen) : RecyclerView.Adapter
{
    const int TypeCount = 0, TypeGroup = 1, TypeTask = 2;

    IReadOnlyList<ListRow> rows = [];

    public void Submit(IReadOnlyList<ListRow> next)
    {
        rows = next;
        NotifyDataSetChanged();
    }

    public override int ItemCount => rows.Count;

    public override int GetItemViewType(int position) => rows[position] switch
    {
        CountRow => TypeCount,
        GroupRow => TypeGroup,
        _ => TypeTask,
    };

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var layout = viewType switch
        {
            TypeCount => Resource.Layout.item_count,
            TypeGroup => Resource.Layout.item_group_header,
            _ => Resource.Layout.item_task,
        };
        return new Holder(LayoutInflater.From(parent.Context)!.Inflate(layout, parent, false)!);
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        var view = holder.ItemView;
        var context = view.Context!;
        switch (rows[position])
        {
            case CountRow count:
                ((TextView)view).Text = context.GetString(Resource.String.task_count, count.Count);
                break;
            case GroupRow group:
                view.FindViewById<TextView>(Resource.Id.group_name)!.Text = group.Name;
                view.FindViewById<TextView>(Resource.Id.group_count)!.Text = group.Count.ToString();
                break;
            case TaskRow task:
                TaskViews.BindTaskRow(view, task.Entry, showStatusName);
                ((ListItemLayout)view).UpdateAppearance(task.Index, task.GroupSize);
                view.FindViewById<View>(Resource.Id.task_card)!.SetOnClickListener(new ClickListener(() => onOpen(task.Entry)));
                break;
        }
    }

    sealed class Holder(View view) : RecyclerView.ViewHolder(view);
}
