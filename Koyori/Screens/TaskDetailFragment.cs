using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Google.Android.Material.AppBar;
using Google.Android.Material.Dialog;
using Google.Android.Material.ListItem;
using Google.Android.Material.TextField;
using Koyori.Data;
using Koyori.Markdown;
using Koyori.Ui;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace Koyori.Screens;

/// <summary>
/// タスク詳細。ステータスと優先度はその場で変えられ、コメントを読み書きできる。
/// サブタスクはここに並べる(一覧には出さない)。
/// </summary>
public sealed class TaskDetailFragment : Fragment
{
    const string ArgTaskId = "task_id";

    static IKoyoriStore Store => Services.Store;

    Guid taskId;
    int loadVersion;
    TaskEntry? entry;
    IReadOnlyList<ProjectStatus> statuses = [];
    string? mentionsJson;

    public static TaskDetailFragment Create(Guid taskId)
    {
        var args = new Bundle();
        args.PutString(ArgTaskId, taskId.ToString());
        return new TaskDetailFragment { Arguments = args };
    }

    public override View OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.screen_task_detail, container, false)!;

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);
        var context = RequireContext();
        taskId = Guid.Parse(RequireArguments().GetString(ArgTaskId)!);

        view.FindViewById<MaterialToolbar>(Resource.Id.toolbar)!.NavigationClick +=
            (_, _) => RequireActivity().OnBackPressedDispatcher.OnBackPressed();

        var scroll = view.FindViewById<View>(Resource.Id.detail_scroll)!;
        TaskViews.OnSystemBarInsets(view, insets =>
            scroll.SetPadding(insets.Left, 0, insets.Right, insets.Bottom + context.Dp(24)));

        var input = view.FindViewById<TextInputEditText>(Resource.Id.comment_input)!;
        var inputLayout = view.FindViewById<TextInputLayout>(Resource.Id.comment_input_layout)!;
        inputLayout.SetEndIconOnClickListener(new ClickListener(async () =>
        {
            var body = input.Text?.Trim();
            if (string.IsNullOrEmpty(body)) return;
            inputLayout.Enabled = false;
            await Store.AddCommentAsync(taskId, body);
            if (View is null) return;
            input.Text = string.Empty;
            inputLayout.Enabled = true;
            Reload();
        }));

        Reload();
    }

    async void Reload()
    {
        var version = ++loadVersion;
        try
        {
            var loaded = await Store.GetTaskAsync(taskId);
            if (loaded is null)
            {
                if (version == loadVersion && View is not null) RequireActivity().OnBackPressedDispatcher.OnBackPressed();
                return;
            }
            var statusesTask = Store.GetStatusesAsync(loaded.Project.Id);
            var subtasks = Store.GetSubtasksAsync(taskId);
            var comments = Store.GetCommentsAsync(taskId);
            var mentions = Store.GetMentionsJsonAsync(taskId);
            await Task.WhenAll(statusesTask, subtasks, comments, mentions);
            if (version != loadVersion || View is null) return;

            entry = loaded;
            statuses = statusesTask.Result;
            mentionsJson = mentions.Result;
            Render(loaded, subtasks.Result, comments.Result);
        }
        catch (Exception)
        {
            if (version != loadVersion || View is null) return;
            Toast.MakeText(RequireContext(), Resource.String.load_failed, ToastLength.Short)!.Show();
        }
    }

    void Render(TaskEntry task, IReadOnlyList<TaskEntry> subtasks, IReadOnlyList<Comment> comments)
    {
        var view = View!;
        var context = RequireContext();
        var muted = context.Themed(Resource.Attribute.colorOnSurfaceVariant);

        view.FindViewById<MaterialToolbar>(Resource.Id.toolbar)!.Title = task.Ref;
        view.FindViewById<TextView>(Resource.Id.detail_title)!.Text = task.Task.Title;
        view.FindViewById<View>(Resource.Id.detail_loading)!.Visibility = ViewStates.Gone;
        view.FindViewById<View>(Resource.Id.detail_scroll)!.Visibility = ViewStates.Visible;

        // 項目の並び。ステータスと優先度は押すと選び直せる
        var properties = new List<(int Label, string Value, Drawable? Icon, Color? Color, Action? OnClick)>
        {
            (Resource.String.property_status, task.Status.Name, TaskViews.StatusDrawable(context, task.Status, 20), null, PickStatus),
            (Resource.String.property_priority, GetString(TaskViews.PriorityLabel(task.Task.Priority)),
                TaskViews.TintedIcon(context, Resource.Drawable.ic_bars, TaskViews.PriorityColor(task.Task.Priority)), null, PickPriority),
            (Resource.String.property_assignees,
                task.Task.Assignees.Count == 0 ? GetString(Resource.String.value_none) : string.Join("、", task.Task.Assignees.Select(m => m.Username)),
                null, null, null),
        };
        if (task.Task.Deadline is { } deadline && task.DueInDays is { } days)
        {
            var text = GetString(Resource.String.deadline_with_date, new Java.Lang.String(TaskViews.DeadlineText(context, days)), new Java.Lang.String(deadline.ToString("M/d")));
            properties.Add((Resource.String.property_deadline, text, null, task.IsOverdue ? Color.ParseColor("#DC2626") : null, null));
        }
        else
        {
            properties.Add((Resource.String.property_deadline, GetString(Resource.String.value_none), null, null, null));
        }
        if (task.Task.Labels.Count > 0)
        {
            properties.Add((Resource.String.property_labels, string.Join("、", task.Task.Labels.Select(l => l.Name)), null, null, null));
        }
        properties.Add((Resource.String.property_project, task.Project.Name, null, null, null));
        properties.Add((Resource.String.property_creator, task.Task.CreatedBy.Username, null, null, null));

        var propertyList = view.FindViewById<LinearLayout>(Resource.Id.detail_properties)!;
        propertyList.RemoveAllViews();
        for (var i = 0; i < properties.Count; i++)
        {
            var (label, value, icon, color, onClick) = properties[i];
            var row = LayoutInflater.Inflate(Resource.Layout.item_property, propertyList, false)!;
            row.FindViewById<TextView>(Resource.Id.property_label)!.SetText(label);
            var valueView = row.FindViewById<TextView>(Resource.Id.property_value)!;
            valueView.Text = value;
            if (color is { } tint) valueView.SetTextColor(tint);
            if (icon is not null)
            {
                icon.SetBounds(0, 0, context.Dp(20), context.Dp(20));
                valueView.SetCompoundDrawablesRelative(icon, null, null, null);
            }
            var card = row.FindViewById<View>(Resource.Id.property_card)!;
            card.Clickable = onClick is not null;
            if (onClick is not null) card.SetOnClickListener(new ClickListener(onClick));
            propertyList.AddView(row);
            ((ListItemLayout)row).UpdateAppearance(i, properties.Count);
        }

        var hasDescription = !string.IsNullOrWhiteSpace(task.Task.Description);
        view.FindViewById<View>(Resource.Id.label_description)!.Visibility = hasDescription ? ViewStates.Visible : ViewStates.Gone;
        view.FindViewById<View>(Resource.Id.description_card)!.Visibility = hasDescription ? ViewStates.Visible : ViewStates.Gone;
        if (hasDescription)
        {
            var description = task.Task.Description!;
            MarkdownRenderer.Render(
                view.FindViewById<LinearLayout>(Resource.Id.detail_description)!,
                Pulse.Parse(description, mentionsJson),
                new MarkdownActions
                {
                    OpenTask = OpenTaskByRef,
                    OpenDriveFile = OpenDriveFile,
                    LoadDriveFile = LoadDriveFile,
                    // チェックを押したら、本文のその 1 文字を書き換えて保存する
                    ToggleCheck = async (offset, isChecked) =>
                    {
                        await Store.UpdateDescriptionAsync(taskId, Pulse.ToggleCheck(description, offset, isChecked));
                        if (View is not null) Reload();
                    },
                });
        }

        var subtaskList = view.FindViewById<LinearLayout>(Resource.Id.detail_subtasks)!;
        subtaskList.RemoveAllViews();
        view.FindViewById<View>(Resource.Id.label_subtasks)!.Visibility = subtasks.Count > 0 ? ViewStates.Visible : ViewStates.Gone;
        for (var i = 0; i < subtasks.Count; i++)
        {
            var subtask = subtasks[i];
            var row = LayoutInflater.Inflate(Resource.Layout.item_task, subtaskList, false)!;
            TaskViews.BindTaskRow(row, subtask, showStatusName: true);
            row.FindViewById<View>(Resource.Id.task_card)!.SetOnClickListener(
                new ClickListener(() => ((IAppHost)RequireActivity()).OpenTask(subtask.Task.Id)));
            subtaskList.AddView(row);
            ((ListItemLayout)row).UpdateAppearance(i, subtasks.Count);
        }

        var commentList = view.FindViewById<LinearLayout>(Resource.Id.detail_comments)!;
        commentList.RemoveAllViews();
        foreach (var comment in comments)
        {
            var row = LayoutInflater.Inflate(Resource.Layout.item_comment, commentList, false)!;
            row.FindViewById<ViewGroup>(Resource.Id.comment_avatar)!.AddView(TaskViews.Avatar(context, comment.Author.Username, 32));
            row.FindViewById<TextView>(Resource.Id.comment_author)!.Text = comment.Author.Username;
            row.FindViewById<TextView>(Resource.Id.comment_time)!.Text = comment.CreatedAt.ToString("M/d H:mm");
            MarkdownRenderer.Render(
                row.FindViewById<LinearLayout>(Resource.Id.comment_body)!,
                Pulse.Parse(comment.Body, mentionsJson),
                new MarkdownActions { OpenTask = OpenTaskByRef, OpenDriveFile = OpenDriveFile, LoadDriveFile = LoadDriveFile });
            commentList.AddView(row);
        }
    }

    /// 本文中の `KEY-N` を押したとき。見つからなければ何もしない
    async void OpenTaskByRef(string projectKey, int seqId)
    {
        var found = await Store.FindTaskAsync(projectKey, seqId);
        if (found is not null && View is not null) ((IAppHost)RequireActivity()).OpenTask(found.Task.Id);
    }

    void OpenDriveFile(string fileId)
    {
        if (Guid.TryParse(fileId, out var id)) ((IAppHost)RequireActivity()).OpenDriveFile(id);
    }

    static Task<string?> LoadDriveFile(string fileId) =>
        Guid.TryParse(fileId, out var id) ? Store.DownloadDriveFileAsync(id) : Task.FromResult<string?>(null);

    void PickStatus()
    {
        if (entry is not { } task) return;
        var ordered = statuses.OrderBy(s => s.Position).ToArray();
        Pick(Resource.String.property_status, ordered.Select(s => s.Name).ToArray(), Array.FindIndex(ordered, s => s.Id == task.Status.Id),
            index => Store.UpdateStatusAsync(taskId, ordered[index].Id));
    }

    void PickPriority()
    {
        if (entry is not { } task) return;
        var all = Enum.GetValues<Priority>();
        Pick(Resource.String.property_priority, all.Select(p => GetString(TaskViews.PriorityLabel(p))).ToArray(), Array.IndexOf(all, task.Task.Priority),
            index => Store.UpdatePriorityAsync(taskId, all[index]));
    }

    /// 選ぶとすぐ保存する。表示は保存後の値に従う
    void Pick(int title, string[] items, int selected, Func<int, Task> save)
    {
        new MaterialAlertDialogBuilder(RequireContext())
            .SetTitle(title)!
            .SetSingleChoiceItems(items, selected, async (sender, e) =>
            {
                (sender as Android.Content.IDialogInterface)?.Dismiss();
                if (e.Which == selected) return;
                await save(e.Which);
                if (View is not null) Reload();
            })!
            .Show();
    }
}
