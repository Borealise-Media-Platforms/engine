// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Borealise.Engine.Platform;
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
    private volatile bool _password; // set by the game thread, read as the keyboard connects
    private int _keyboardHeight; // screen pixels it covers, UI thread
    private volatile float _fieldBottom; // screen pixels from the view's top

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
            outAttrs.InputType = InputTypes.ClassText | (_password ? InputTypes.TextVariationPassword : InputTypes.TextFlagNoSuggestions);
            outAttrs.ImeOptions = (ImeFlags)ImeAction.Done | ImeFlags.NoExtractUi | ImeFlags.NoFullscreen;
        }

        return new Connection(this, _input);
    }

    /// <summary>Game thread, every frame: the keyboard follows the focused text field.</summary>
    public void ShowKeyboard(bool show, bool password, float fieldBottom)
    {
        var moved = show && MathF.Abs(fieldBottom - _fieldBottom) > 1f;
        if (moved)
        {
            _fieldBottom = fieldBottom;
        }

        if (show == _keyboard && password == _password)
        {
            if (moved)
            {
                Post(Reveal);
            }

            return;
        }

        (_keyboard, _password) = (show, password);
        Post(() =>
        {
            if (show)
            {
                RequestFocus();
                Keyboard?.RestartInput(this); // another field: a password is no word to suggest or learn
                Keyboard?.ShowSoftInput(this, ShowFlags.Implicit);
            }
            else
            {
                Keyboard?.HideSoftInputFromWindow(WindowToken, HideSoftInputFlags.None);
            }

            Reveal();
        });
    }

    /// <summary>A tap: brings back a keyboard the player put away while its field kept the focus.</summary>
    public void Tapped()
    {
        if (_keyboard)
        {
            Keyboard?.RestartInput(this); // another field, or the caret elsewhere in this one: the open word is no longer before it
            Keyboard?.ShowSoftInput(this, ShowFlags.Implicit);
        }
    }

    /// <summary>The keyboard covers this many screen pixels from the bottom now (0: it is away).</summary>
    public void KeyboardCovers(int height)
    {
        if (height != _keyboardHeight)
        {
            _keyboardHeight = height;
            Reveal();
        }
    }

    /// <summary>Puts what the game copied on the phone's clipboard. Any thread.</summary>
    public void Copy(string text) => Post(() =>
    {
        if (Context!.GetSystemService(Context.ClipboardService) is Android.Content.ClipboardManager clipboard)
        {
            clipboard.PrimaryClip = ClipData.NewPlainText("", text);
        }
    });

    private InputMethodManager? Keyboard => (InputMethodManager?)Context!.GetSystemService(Context.InputMethodService);

    /// <summary>
    /// Moves the picture up until the field shows above the keyboard. Moved, not resized: what a keyboard leaves of a
    /// phone on its side is too low to lay the game out in. Touches stay right, they are in the view's own space.
    /// </summary>
    private void Reveal()
    {
        var hidden = _keyboard && _keyboardHeight > 0 ? _fieldBottom + (12f * Resources!.DisplayMetrics!.Density) - (Height - _keyboardHeight) : 0f;
        TranslationY = -System.Math.Clamp(hidden, 0f, (float)_keyboardHeight);
    }

    private sealed class Connection(View view, AndroidInput input) : BaseInputConnection(view, false)
    {
        private readonly TextComposition _word = new(input.Type, () => input.Press(Key.Backspace));

        public override bool SetComposingText(ICharSequence? text, int newCursorPosition)
        {
            _word.Set(text?.ToString() ?? "");
            return true;
        }

        public override bool FinishComposingText()
        {
            _word.Finish();
            return true;
        }

        public override bool CommitText(ICharSequence? text, int newCursorPosition)
        {
            _word.Commit(text?.ToString() ?? "");
            return true;
        }

        public override bool DeleteSurroundingText(int beforeLength, int afterLength)
        {
            _word.Delete(beforeLength);
            return DeleteAfter(afterLength);
        }

        public override bool DeleteSurroundingTextInCodePoints(int beforeLength, int afterLength)
        {
            _word.DeleteCharacters(beforeLength);
            return DeleteAfter(afterLength);
        }

        private bool DeleteAfter(int count)
        {
            for (var i = 0; i < count; i++)
            {
                input.Press(Key.Delete);
            }

            return true;
        }

        public override bool PerformEditorAction(ImeAction actionCode)
        {
            _word.Finish();
            input.Press(Key.Enter);
            return true;
        }
    }
}
