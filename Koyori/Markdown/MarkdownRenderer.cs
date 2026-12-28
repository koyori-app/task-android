using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Method;
using Android.Text.Style;
using Android.Util;
using Android.Views;
using Google.Android.Material.CheckBox;
using Google.Android.Material.Divider;
using Koyori.Ui;

namespace Koyori.Markdown;

/// <summary>本文の中で起きた操作を、画面へ伝える。</summary>
public sealed class MarkdownActions
{
    /// 本文中の `KEY-N` を押した
    public Action<string, int>? OpenTask { get; init; }
    /// チェックリストの印を押した(書き換える位置, 押したあとの状態)。null なら押せない
    public Action<int, bool>? ToggleCheck { get; init; }
    /// Drive のファイル(リンクや画像)を押した。引数はファイルの ID
    public Action<string>? OpenDriveFile { get; init; }
    /// Drive のファイルの中身を端末に置き、その場所を返す(本文の中に画像を出すのに使う)
    public Func<string, Task<string?>>? LoadDriveFile { get; init; }
}

/// <summary>
/// 文書ツリーを Android の部品に写す。ブロック 1 つが部品 1 つに当たる。
/// 文中の装飾は、文字に span を付けて 1 つの TextView で描く。
/// </summary>
public static class MarkdownRenderer
{
    public static void Render(LinearLayout container, IReadOnlyList<MdBlock> blocks, MarkdownActions actions)
    {
        container.RemoveAllViews();
        AddBlocks(container, blocks, actions);
    }

    static void AddBlocks(LinearLayout container, IReadOnlyList<MdBlock> blocks, MarkdownActions actions)
    {
        var context = container.Context!;
        foreach (var block in blocks)
        {
            var view = Block(context, block, actions);
            var layout = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            if (container.ChildCount > 0) layout.TopMargin = context.Dp(block is MdHeading ? 16 : 10);
            container.AddView(view, layout);
        }
    }

    static View Block(Context context, MdBlock block, MarkdownActions actions) => block switch
    {
        // Drive の画像だけの段落は、画像そのものを出す
        MdParagraph { Content: [MdImage { DriveFileId: { } fileId, MediaKind: "image" } image] } when actions.LoadDriveFile is not null =>
            DriveImage(context, image, fileId, actions),
        MdParagraph p => Text(context, p.Content, actions, Resource.Attribute.textAppearanceBodyLarge),
        MdHeading h => Text(context, h.Content, actions, h.Level switch
        {
            1 => Resource.Attribute.textAppearanceTitleLarge,
            2 => Resource.Attribute.textAppearanceTitleMedium,
            _ => Resource.Attribute.textAppearanceTitleSmall,
        }),
        MdCode c => Code(context, c),
        MdQuote q => Quote(context, q.Blocks, actions, context.Themed(Resource.Attribute.colorOutlineVariant), null),
        MdAlert a => Alert(context, a, actions),
        MdEmbed e => Embed(context, e),
        MdList l => List(context, l, actions),
        MdTable t => Table(context, t, actions),
        MdRule => new MaterialDivider(context),
        _ => new View(context),
    };

    static TextView Text(Context context, IReadOnlyList<MdInline> inlines, MarkdownActions actions, int appearanceAttr)
    {
        var view = new TextView(context);
        var appearance = new TypedValue();
        context.Theme!.ResolveAttribute(appearanceAttr, appearance, true);
        view.SetTextAppearance(appearance.ResourceId);
        view.SetTextColor(context.Themed(Resource.Attribute.colorOnSurface));
        view.SetLineSpacing(0, 1.15f);
        view.SetText(Spans(context, inlines, actions), TextView.BufferType.Spannable);
        // リンクを押せるようにする
        view.MovementMethod = LinkMovementMethod.Instance;
        return view;
    }

    static SpannableStringBuilder Spans(Context context, IReadOnlyList<MdInline> inlines, MarkdownActions actions)
    {
        var text = new SpannableStringBuilder();
        var primary = context.Themed(Resource.Attribute.colorPrimary);
        foreach (var inline in inlines)
        {
            var start = text.Length();
            switch (inline)
            {
                case MdText t:
                    text.Append(t.Text);
                    if (t.Bold || t.Italic)
                    {
                        var style = t.Bold && t.Italic ? TypefaceStyle.BoldItalic : t.Bold ? TypefaceStyle.Bold : TypefaceStyle.Italic;
                        Span(text, new StyleSpan(style), start);
                    }
                    if (t.Strike) Span(text, new StrikethroughSpan(), start);
                    if (t.Code)
                    {
                        Span(text, new TypefaceSpan("monospace"), start);
                        Span(text, new BackgroundColorSpan(context.Themed(Resource.Attribute.colorSurfaceContainerHighest)), start);
                    }
                    switch (t.Link)
                    {
                        case MdTaskLink task when int.TryParse(task.Number, out var number):
                            Span(text, new LinkSpan(primary, underline: false, () => actions.OpenTask?.Invoke(task.Key, number)), start);
                            break;
                        case MdUrlLink url:
                            Span(text, new LinkSpan(primary, underline: true, () => OpenUrl(context, url.Url)), start);
                            break;
                        case MdDriveLink file:
                            Span(text, new LinkSpan(primary, underline: true, () => actions.OpenDriveFile?.Invoke(file.FileId)), start);
                            break;
                    }
                    break;
                case MdMention m:
                    // メンバーは太字、プロジェクトの外の人は普通の字。名前を出せないときは伏せた文言にする
                    text.Append(m.Status switch
                    {
                        "member" or "outside" when m.Name is not null => "@" + m.Name,
                        "member" or "outside" => context.GetString(Resource.String.mention_outside),
                        "gone" => context.GetString(Resource.String.mention_gone),
                        _ => context.GetString(Resource.String.mention_unknown),
                    });
                    if (m.Status == "member" && m.Name is not null) Span(text, new StyleSpan(TypefaceStyle.Bold), start);
                    break;
                case MdImage image:
                    // 画像・動画・音声の読み込みはまだ無い。代わりの文字をリンクにして出す
                    var placeholder = image.MediaKind switch
                    {
                        "video" => Resource.String.video_placeholder,
                        "audio" => Resource.String.audio_placeholder,
                        _ => Resource.String.image_placeholder,
                    };
                    text.Append(context.GetString(placeholder, new Java.Lang.String(image.Alt)));
                    Span(text, new LinkSpan(primary, underline: true, () =>
                    {
                        if (image.DriveFileId is { } fileId) actions.OpenDriveFile?.Invoke(fileId);
                        else OpenUrl(context, image.Url);
                    }), start);
                    break;
            }
        }
        return text;
    }

    /// 本文の中の Drive の画像。読み終えるまでは高さを取らず、読めなければ代わりの文字を出す。押すとファイルの画面で開く
    static View DriveImage(Context context, MdImage image, string fileId, MarkdownActions actions)
    {
        var frame = new FrameLayout(context);
        var view = new ImageView(context) { ContentDescription = image.Alt };
        view.SetAdjustViewBounds(true);
        view.ClipToOutline = true;
        var shape = new GradientDrawable();
        shape.SetCornerRadius(context.Dp(12));
        shape.SetColor(context.Themed(Resource.Attribute.colorSurfaceContainerHighest));
        view.Background = shape;
        view.Click += (_, _) => actions.OpenDriveFile?.Invoke(fileId);
        frame.AddView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        Load();
        return frame;

        async void Load()
        {
            var path = await actions.LoadDriveFile!(fileId);
            var bitmap = path is null ? null : await Task.Run(() => Screens.DriveFileFragment.DecodeForScreen(path, context.Resources!.DisplayMetrics!.WidthPixels));
            if (bitmap is not null)
            {
                view.SetImageBitmap(bitmap);
                return;
            }
            frame.RemoveAllViews();
            frame.AddView(Text(context, [image], actions, Resource.Attribute.textAppearanceBodyLarge));
        }
    }

    static void Span(SpannableStringBuilder text, Java.Lang.Object span, int start) =>
        text.SetSpan(span, start, text.Length(), SpanTypes.ExclusiveExclusive);

    static void OpenUrl(Context context, string url)
    {
        try
        {
            context.StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(url)));
        }
        catch (ActivityNotFoundException)
        {
            // 開けるアプリが無い URL は何もしない
        }
    }

    static View Code(Context context, MdCode code)
    {
        var text = new TextView(context) { Text = code.Code, Typeface = Typeface.Monospace };
        text.SetTextSize(ComplexUnitType.Sp, 13);
        text.SetTextColor(context.Themed(Resource.Attribute.colorOnSurface));
        text.SetTextIsSelectable(true);
        text.SetPadding(context.Dp(12), context.Dp(10), context.Dp(12), context.Dp(10));

        // 長い行は折り返さず、横にスクロールする
        var scroll = new HorizontalScrollView(context) { HorizontalScrollBarEnabled = false };
        var background = new GradientDrawable();
        background.SetColor(context.Themed(Resource.Attribute.colorSurfaceContainerHighest));
        background.SetCornerRadius(context.Dp(12));
        scroll.Background = background;
        scroll.AddView(text);
        return scroll;
    }

    /// 引用と alerts。左に色の線を引き、その右に中身を並べる。alerts は先頭に見出しを付ける
    static View Quote(Context context, IReadOnlyList<MdBlock> blocks, MarkdownActions actions, Color barColor, string? title)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        var bar = new View(context);
        var barShape = new GradientDrawable();
        barShape.SetColor(barColor);
        barShape.SetCornerRadius(context.Dp(2));
        bar.Background = barShape;
        row.AddView(bar, new LinearLayout.LayoutParams(context.Dp(4), ViewGroup.LayoutParams.MatchParent));

        var content = new LinearLayout(context) { Orientation = Orientation.Vertical };
        if (title is not null)
        {
            var heading = new TextView(context) { Text = title };
            heading.SetTextSize(ComplexUnitType.Sp, 14);
            heading.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
            heading.SetTextColor(barColor);
            content.AddView(heading);
        }
        AddBlocks(content, blocks, actions);
        row.AddView(content, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { MarginStart = context.Dp(12) });
        return row;
    }

    /// GitHub の alerts。見出しは Web 版と同じ英語の 5 つ、色は種類ごとに決める
    static View Alert(Context context, MdAlert alert, MarkdownActions actions)
    {
        var (title, color) = alert.Kind switch
        {
            "tip" => (Resource.String.alert_tip, "#16A34A"),
            "important" => (Resource.String.alert_important, "#9333EA"),
            "warning" => (Resource.String.alert_warning, "#CA8A04"),
            "caution" => (Resource.String.alert_caution, "#DC2626"),
            _ => (Resource.String.alert_note, "#2563EB"),
        };
        return Quote(context, alert.Blocks, actions, Color.ParseColor(color), context.GetString(title));
    }

    /// 埋め込める URL。ネイティブでは再生せず、サービス名の付いたカードにして、押すとそのアプリかブラウザで開く
    static View Embed(Context context, MdEmbed embed)
    {
        var card = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var shape = new GradientDrawable();
        shape.SetColor(context.Themed(Resource.Attribute.colorSurfaceContainerHighest));
        shape.SetCornerRadius(context.Dp(12));
        card.Background = shape;
        card.SetPadding(context.Dp(14), context.Dp(12), context.Dp(14), context.Dp(12));
        card.Clickable = true;
        card.Click += (_, _) => OpenUrl(context, embed.Url);

        var service = new TextView(context);
        service.SetText(embed.Provider switch
        {
            "youtube" => Resource.String.embed_youtube,
            "vimeo" => Resource.String.embed_vimeo,
            "x" => Resource.String.embed_x,
            "figma" => Resource.String.embed_figma,
            "google_maps" => Resource.String.embed_google_maps,
            "spotify" => Resource.String.embed_spotify,
            "codepen" => Resource.String.embed_codepen,
            _ => Resource.String.embed_other,
        });
        service.SetTextSize(ComplexUnitType.Sp, 14);
        service.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        service.SetTextColor(context.Themed(Resource.Attribute.colorOnSurface));
        card.AddView(service);

        var url = new TextView(context) { Text = embed.Url };
        url.SetTextSize(ComplexUnitType.Sp, 12);
        url.SetTextColor(context.Themed(Resource.Attribute.colorOnSurfaceVariant));
        url.SetMaxLines(1);
        url.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        card.AddView(url);
        return card;
    }

    static View List(Context context, MdList list, MarkdownActions actions)
    {
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var number = list.Start ?? 1;
        foreach (var item in list.Items)
        {
            var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
            if (item.Checked is { } isChecked)
            {
                var box = new MaterialCheckBox(context) { Checked = isChecked };
                box.SetMinimumWidth(0);
                box.SetMinimumHeight(0);
                box.SetPadding(0, 0, 0, 0);
                if (actions.ToggleCheck is { } toggle && item.CheckOffset is { } offset)
                {
                    box.Click += (_, _) => toggle(offset, box.Checked);
                }
                else
                {
                    box.Enabled = false;
                }
                row.AddView(box, new LinearLayout.LayoutParams(context.Dp(32), context.Dp(28)));
            }
            else
            {
                var marker = new TextView(context) { Text = list.Ordered ? $"{number}." : "•", Gravity = GravityFlags.End };
                marker.SetTextSize(ComplexUnitType.Sp, 16);
                marker.SetTextColor(context.Themed(Resource.Attribute.colorOnSurfaceVariant));
                row.AddView(marker, new LinearLayout.LayoutParams(context.Dp(24), ViewGroup.LayoutParams.WrapContent) { MarginEnd = context.Dp(8) });
            }
            number++;

            var content = new LinearLayout(context) { Orientation = Orientation.Vertical };
            AddBlocks(content, item.Blocks, actions);
            row.AddView(content, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));

            var layout = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            if (column.ChildCount > 0) layout.TopMargin = context.Dp(4);
            column.AddView(row, layout);
        }
        return column;
    }

    static View Table(Context context, MdTable table, MarkdownActions actions)
    {
        var grid = new TableLayout(context);
        var line = context.Themed(Resource.Attribute.colorOutlineVariant);

        void AddRow(IReadOnlyList<IReadOnlyList<MdInline>> cells, bool isHead)
        {
            var row = new TableRow(context);
            for (var i = 0; i < cells.Count; i++)
            {
                var cell = Text(context, cells[i], actions, Resource.Attribute.textAppearanceBodyMedium);
                if (isHead) cell.SetTypeface(cell.Typeface, TypefaceStyle.Bold);
                cell.Gravity = (i < table.Align.Count ? table.Align[i] : "none") switch
                {
                    "right" => GravityFlags.End,
                    "center" => GravityFlags.CenterHorizontal,
                    _ => GravityFlags.Start,
                };
                cell.SetPadding(context.Dp(12), context.Dp(8), context.Dp(12), context.Dp(8));
                var border = new GradientDrawable();
                border.SetStroke(1, line);
                if (isHead) border.SetColor(context.Themed(Resource.Attribute.colorSurfaceContainerHigh));
                cell.Background = border;
                row.AddView(cell, new TableRow.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent));
            }
            grid.AddView(row);
        }

        AddRow(table.Head, isHead: true);
        foreach (var row in table.Rows) AddRow(row, isHead: false);

        // 列が多い表は横にスクロールする
        var scroll = new HorizontalScrollView(context) { HorizontalScrollBarEnabled = false };
        scroll.AddView(grid);
        return scroll;
    }

    /// 押せる文字。タスクへの参照は下線なし、URL は下線あり
    sealed class LinkSpan(Color color, bool underline, Action onClick) : ClickableSpan
    {
        public override void OnClick(View widget) => onClick();

        public override void UpdateDrawState(TextPaint ds)
        {
            ds.Color = color;
            ds.UnderlineText = underline;
        }
    }
}
