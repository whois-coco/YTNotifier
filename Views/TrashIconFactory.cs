using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Path    = System.Windows.Shapes.Path;

namespace YTNotifier.Views;

/// <summary>削除ボタン用のゴミ箱アイコン（Lucide 由来）を組み立てる。
/// チャンネル行の削除ボタンと時間指定カードの削除ボタンで共用する</summary>
internal static class TrashIconFactory
{
    // ゴミ箱アイコンの図形データ（縦線2本・本体・ふたの線・取っ手）
    private static readonly string[] TrashIconPathData =
        { "M10 11v6", "M14 11v6", "M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6", "M3 6h18", "M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2" };

    /// <summary>線の色を画面のテーマ切り替えに追従させて（リソース参照で）ゴミ箱アイコンを組み立てる</summary>
    /// <param name="canvasSize">Canvas の一辺（元絵柄の座標系）</param>
    /// <param name="strokeThickness">線の太さ</param>
    /// <param name="strokeBrushKey">線の色のブラシキー</param>
    internal static Canvas BuildFollowingTheme(double canvasSize, double strokeThickness, string strokeBrushKey)
    {
        var trashCanvas = new Canvas { Width = canvasSize, Height = canvasSize };
        foreach (var pathData in TrashIconPathData)
        {
            var trashPath = CreateTrashPath(pathData, strokeThickness);
            trashPath.SetResourceReference(Path.StrokeProperty, strokeBrushKey);
            trashCanvas.Children.Add(trashPath);
        }
        return trashCanvas;
    }

    /// <summary>組み立てた時点の色を線に入れて（テーマ切り替えには追従しない）ゴミ箱アイコンを組み立てる</summary>
    /// <param name="canvasSize">Canvas の一辺（元絵柄の座標系）</param>
    /// <param name="strokeThickness">線の太さ</param>
    /// <param name="strokeBrushKey">線の色のブラシキー</param>
    /// <param name="resources">ブラシキーを引くリソース辞書</param>
    internal static Canvas BuildWithCurrentColor(double canvasSize, double strokeThickness, string strokeBrushKey, ResourceDictionary resources)
    {
        var strokeBrush = (Brush)resources[strokeBrushKey];
        var trashCanvas = new Canvas { Width = canvasSize, Height = canvasSize };
        foreach (var pathData in TrashIconPathData)
        {
            var trashPath = CreateTrashPath(pathData, strokeThickness);
            trashPath.Stroke = strokeBrush;
            trashCanvas.Children.Add(trashPath);
        }
        return trashCanvas;
    }

    // 色以外の共通の線の設定（角を丸め、塗りは透明）
    private static Path CreateTrashPath(string pathData, double strokeThickness)
    {
        return new Path
        {
            Data               = Geometry.Parse(pathData),
            StrokeThickness    = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap   = PenLineCap.Round,
            StrokeLineJoin     = PenLineJoin.Round,
            Fill               = Brushes.Transparent
        };
    }
}
