// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Java.Lang;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The surface the game draws to, and the target of the on-screen keyboard: while a UI text field has focus
/// (<see cref="InputState.TextEntry"/>) the game thread asks for the keyboard (<see cref="ShowKeyboard"/>), and what
/// the keyboard commits reaches the game as typed text, deletions as Backspace.
/// </summary>
internal sealed class GameView : SurfaceView
{
    private readonly AndroidInput _input;
    private bool _keyboard;

    public GameView(Context context, AndroidInput input)
        : base(context)
    {
        _input = input;
        Focusable = true;
        FocusableInTouchMode = true;
    }

    public override bool OnCheckIsTextEditor() => true;

    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
    {
        if (outAttrs is not null)
        {
            outAttrs.InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions;
            outAttrs.ImeOptions = (ImeFlags)ImeAction.Done | ImeFlags.NoExtractUi | ImeFlags.NoFullscreen;
        }

        return new Connection(this, _input);
    }

    /// <summary>Shows or hides the on-screen keyboard (from any thread; applied on the UI thread).</summary>
    public void ShowKeyboard(bool show)
    {
        if (show == _keyboard)
        {
            return;
        }

        _keyboard = show;
        Post(() =>
        {
            var manager = (InputMethodManager?)Context!.GetSystemService(Context.InputMethodService);
            if (show)
            {
                RequestFocus();
                manager?.ShowSoftInput(this, ShowFlags.Implicit);
            }
            else
            {
                manager?.HideSoftInputFromWindow(WindowToken, HideSoftInputFlags.None);
            }
        });
    }

    /// <summary>The keyboard's edits: no text is kept here (the game's field holds it), only passed on.</summary>
    private sealed class Connection(View view, AndroidInput input) : BaseInputConnection(view, false)
    {
        public override bool CommitText(ICharSequence? text, int newCursorPosition)
        {
            input.Type(text?.ToString() ?? "");
            return true;
        }

        public override bool DeleteSurroundingText(int beforeLength, int afterLength)
        {
            for (var i = 0; i < beforeLength; i++)
            {
                input.Press(Key.Backspace);
            }

            for (var i = 0; i < afterLength; i++)
            {
                input.Press(Key.Delete);
            }

            return true;
        }

        public override bool PerformEditorAction(ImeAction actionCode)
        {
            input.Press(Key.Enter);
            return true;
        }
    }
}
