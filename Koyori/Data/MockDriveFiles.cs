using Android.Graphics;
using Android.Graphics.Pdf;

namespace Koyori.Data;

/// <summary>
/// 仮の Drive のファイル。中身は実行時に作ってキャッシュに置く(バイナリをリポジトリに入れないため)。
/// 本物の実装では、ここが「認証を付けて API から取り、キャッシュに保存する」に替わる。
/// </summary>
static class MockDriveFiles
{
    /// ファイルを(無ければ作って)キャッシュに置き、その場所を返す。中身を用意できない種類は null
    public static string? Materialize(DriveFile file)
    {
        var directory = System.IO.Path.Combine(Android.App.Application.Context.CacheDir!.AbsolutePath, "mock-drive");
        Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(directory, file.Id + System.IO.Path.GetExtension(file.Name));
        if (File.Exists(path)) return path;

        switch (DriveFile.KindOf(file.Name))
        {
            case DriveFileKind.Pdf: WritePdf(path, file.Name); break;
            case DriveFileKind.Image: WriteImage(path, file.Name); break;
            case DriveFileKind.Audio: WriteWav(path); break;
            // 動画は実行時に作れないので、仮データには中身が無い(「開けない」ときの表示の確認に使う)
            default: return null;
        }
        return path;
    }

    /// A4 縦で 3 ページ。ページごとに見出しと罫線を描く
    static void WritePdf(string path, string name)
    {
        using var document = new PdfDocument();
        using var heading = new Paint(PaintFlags.AntiAlias) { TextSize = 28, Color = Color.Black };
        using var body = new Paint(PaintFlags.AntiAlias) { TextSize = 13, Color = Color.DarkGray };
        using var rule = new Paint { Color = Color.LightGray, StrokeWidth = 1 };
        for (var number = 1; number <= 3; number++)
        {
            var page = document.StartPage(new PdfDocument.PageInfo.Builder(595, 842, number).Create())!;
            var canvas = page.Canvas!;
            canvas.DrawText(name, 56, 96, heading);
            canvas.DrawText($"{number} / 3 ページ(仮のファイル)", 56, 124, body);
            for (var line = 0; line < 22; line++)
            {
                var y = 180 + line * 28;
                canvas.DrawLine(56, y, 539, y, rule);
                if (line % 4 == 0) canvas.DrawText($"第 {number} 章 {line / 4 + 1} 節", 56, y - 8, body);
            }
            document.FinishPage(page);
        }
        using var stream = File.Create(path);
        document.WriteTo(stream);
    }

    static void WriteImage(string path, string name)
    {
        using var bitmap = Bitmap.CreateBitmap(1200, 800, Bitmap.Config.Argb8888!);
        using var canvas = new Canvas(bitmap);
        canvas.DrawColor(Color.ParseColor("#F1F5F9"));
        using var box = new Paint(PaintFlags.AntiAlias);
        string[] colors = ["#3B82F6", "#A855F7", "#22C55E"];
        for (var i = 0; i < colors.Length; i++)
        {
            box.Color = Color.ParseColor(colors[i]);
            canvas.DrawRoundRect(120 + i * 340, 280, 400 + i * 340, 480, 24, 24, box);
        }
        using var text = new Paint(PaintFlags.AntiAlias) { TextSize = 44, Color = Color.ParseColor("#1E293B") };
        canvas.DrawText(name, 120, 180, text);
        using var stream = File.Create(path);
        bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream);
    }

    /// 440 Hz の音を 3 秒(16 ビット・モノラル・22,050 Hz の WAV)
    static void WriteWav(string path)
    {
        const int rate = 22050, seconds = 3;
        var samples = rate * seconds;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var i = 0; i < samples; i++)
        {
            // 始めと終わりを滑らかにして、ぷつっという音を避ける
            var fade = Math.Min(1.0, Math.Min(i, samples - i) / (rate * 0.05));
            writer.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 8000 * fade));
        }
    }
}
