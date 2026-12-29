// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>What is drawn under a script's letters: a wavy line under each problem, and a box around what was searched for.</summary>
internal sealed class CodeMarks : IBackgroundRenderer
{
    private static readonly Pen ErrorPen = new(ShellTheme.Error, 1.2), WarningPen = new(ShellTheme.Warning, 1.2);
    private static readonly SolidColorBrush MatchBrush = new(Color.FromArgb(0x55, 0xF0, 0xC0, 0x5A));
    private readonly TextDocument _document;
    private readonly TextView _view;
    private readonly TextSegmentCollection<Mark> _problems; // moves along while somebody types before them

    private sealed class Mark(CodeProblem problem) : TextSegment
    {
        public CodeProblem Problem => problem;
    }

    public CodeMarks(TextDocument document, TextView view)
    {
        (_document, _view) = (document, view);
        _problems = new TextSegmentCollection<Mark>(document);
        view.BackgroundRenderers.Add(this);
    }

    public KnownLayer Layer => KnownLayer.Selection;

    /// <summary>Where the searched text is, and its length.</summary>
    public (IReadOnlyList<int> At, int Length) Matches
    {
        get;
        set
        {
            field = value;
            _view.InvalidateLayer(Layer);
        }
    } = ([], 0);

    public void Show(IEnumerable<CodeProblem> problems)
    {
        _problems.Clear();
        foreach (var problem in problems)
        {
            var (from, length) = Place(problem);
            _problems.Add(new Mark(problem) { StartOffset = from, Length = length });
        }

        _view.InvalidateLayer(Layer);
    }

    /// <summary>What is wrong at a place in the text; empty when nothing is.</summary>
    public string At(int offset) => string.Join("\n", _problems.FindSegmentsContaining(offset).Select(m => m.Problem.Message).Distinct());

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(textView);
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (textView.VisualLines is not { Count: > 0 } lines)
        {
            return;
        }

        var (from, to) = (lines[0].FirstDocumentLine.Offset, lines[^1].LastDocumentLine.EndOffset);
        foreach (var at in Matches.At.Where(m => m >= from && m + Matches.Length <= to))
        {
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = at, Length = Matches.Length }))
            {
                drawingContext.DrawRectangle(MatchBrush, null, rect, 2, 2);
            }
        }

        foreach (var mark in _problems.FindOverlappingSegments(from, to - from))
        {
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, mark))
            {
                Wave(drawingContext, mark.Problem.IsError ? ErrorPen : WarningPen, rect);
            }
        }
    }

    private static void Wave(DrawingContext context, Pen pen, Rect under)
    {
        var wave = new StreamGeometry();
        using (var draw = wave.Open())
        {
            var (x, y, up) = (under.Left, under.Bottom - 1, false);
            draw.BeginFigure(new Point(x, y), false);
            for (var end = Math.Max(under.Right, x + 6); x < end; up = !up)
            {
                x += 2.5;
                draw.LineTo(new Point(x, up ? y : y - 2.5));
            }

            draw.EndFigure(false);
        }

        context.DrawGeometry(null, pen, wave);
    }

    /// <summary>The letters a problem is about: those it was given with, or the word at its line and column. Never nothing: a missing semicolon marks the letter before it.</summary>
    private (int From, int Length) Place(CodeProblem problem)
    {
        var length = _document.TextLength;
        var from = problem.From is { } known ? Math.Clamp(known, 0, length) : _document.GetOffset(Math.Clamp(problem.Line, 1, _document.LineCount), Math.Max(1, problem.Column));
        var end = from + problem.Length;
        if (problem.From is null)
        {
            while (end < length && (char.IsLetterOrDigit(_document.GetCharAt(end)) || _document.GetCharAt(end) == '_'))
            {
                end++;
            }
        }

        end = Math.Min(end, length);
        if (end <= from)
        {
            (from, end) = from > 0 && _document.GetCharAt(from - 1) != '\n' ? (from - 1, from) : (from, Math.Min(from + 1, length));
        }

        return (from, end - from);
    }
}
