using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YTNotifier.Views;

/// <summary>ドラッグによる行の並べ替えで使う、位置の判定と行のアニメーション（チャンネル一覧・プラグイン一覧で共用）</summary>
internal static class RowReorderAnimator
{
    /// <summary>行をずらすアニメーションの時間（ミリ秒）</summary>
    private const int ReorderAnimDurationMs = 150;

    /// <summary>現在位置と目標位置がほぼ同じとみなす差。これ未満なら行を動かさない</summary>
    private const double SamePositionThreshold = 1;

    /// <summary>行が見つからないときの番号</summary>
    private const int RowNotFoundIndex = -1;

    /// <summary>マウス位置に最も近い中心を持つ行の番号を返す</summary>
    public static int FindNearestIndex(IReadOnlyList<double> rowCenters, double mouseY)
    {
        var nearestIndex = 0;
        var nearestDistance = double.MaxValue;
        for (var centerIndex = 0; centerIndex < rowCenters.Count; centerIndex++)
        {
            var distance = Math.Abs(mouseY - rowCenters[centerIndex]);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestIndex = centerIndex;
            }
        }
        return nearestIndex;
    }

    /// <summary>ドラッグ元が targetIndex にいるように、間の行をずらして見せる</summary>
    public static void AnimateRows(IReadOnlyList<Border> rows, Border sourceRow, int targetIndex)
    {
        var sourceIndex = FindRowIndex(rows, sourceRow);
        if (sourceIndex < 0) return;

        var duration = new Duration(TimeSpan.FromMilliseconds(ReorderAnimDurationMs));
        var sourceRowHeight = sourceRow.ActualHeight + sourceRow.Margin.Bottom;

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            if (row == sourceRow) continue;
            if (row.RenderTransform is not TranslateTransform translateTransform)
            {
                translateTransform = new TranslateTransform(0, 0);
                row.RenderTransform = translateTransform;
            }

            // ドラッグ元が移動したとき、間にある行を反対方向へずらす
            var targetOffset = 0.0;
            if (sourceIndex < targetIndex && rowIndex > sourceIndex && rowIndex <= targetIndex)
            {
                targetOffset = -sourceRowHeight;
            }
            else if (sourceIndex > targetIndex && rowIndex >= targetIndex && rowIndex < sourceIndex)
            {
                targetOffset = sourceRowHeight;
            }

            if (Math.Abs(translateTransform.Y - targetOffset) < SamePositionThreshold) continue;
            translateTransform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(translateTransform.Y, targetOffset, duration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }
    }

    /// <summary>行のずれとアニメーションを解除する</summary>
    public static void ResetRows(IEnumerable<Border> rows)
    {
        foreach (var row in rows)
        {
            if (row.RenderTransform is not TranslateTransform translateTransform) continue;
            translateTransform.BeginAnimation(TranslateTransform.YProperty, null);
            translateTransform.Y = 0;
        }
    }

    private static int FindRowIndex(IReadOnlyList<Border> rows, Border targetRow)
    {
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            if (rows[rowIndex] == targetRow) return rowIndex;
        }
        return RowNotFoundIndex;
    }
}
