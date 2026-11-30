using System;
using MelonLoader;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// A window in the TinyLib menu. Subclass it, draw your controls in <see cref="DrawContent"/>
  /// (GUILayout works), and register it with <see cref="TinyUI.RegisterWindow"/>. TinyLib handles the
  /// rest: the menu style, the title bar with its close "x" and dragging, an "Open ..." button in
  /// the main menu, keeping clicks off the game, the cursor and pausing the game's keys while typing.
  /// <code>
  /// public class HelloWindow : TinyWindow
  /// {
  ///   public HelloWindow() : base("Hello", new Rect(320, 10, 300, 200)) { }
  ///   protected override void DrawContent()
  ///   {
  ///     if (GUILayout.Button("Say hi")) MelonLogger.Msg("Hi!");
  ///   }
  /// }
  /// // in OnInitializeMelon:
  /// TinyUI.RegisterWindow(new HelloWindow());
  /// </code>
  /// Don't use GUILayout.BeginScrollView: Unity's scrollbars crash in this game. Use
  /// <see cref="ScrollList"/> instead.
  /// </summary>
  public abstract class TinyWindow
  {
    /// <summary>Title bar text.</summary>
    public string Title;

    /// <summary>Position and size on screen. With <see cref="FitHeight"/>, the height follows the content.</summary>
    public Rect Rect;

    /// <summary>
    /// Size the height to the content (GUILayout.Window) instead of a fixed height. Good for menus
    /// of buttons; windows with a scrolling list need a fixed height.
    /// </summary>
    public bool FitHeight;

    /// <summary>Show an "Open ..." / "Close ..." button for this window in the main menu.</summary>
    public bool ShowInMainMenu = true;

    /// <summary>Keep drawing it while the menu is hidden with '-' (like the console).</summary>
    public bool StaysWhenMenuHidden;

    /// <summary>Main-menu button order among windows (lower first).</summary>
    public int MenuOrder;

    private bool _open;

    protected TinyWindow(string title, Rect rect)
    {
      Title = title;
      Rect = rect;
    }

    /// <summary>Whether it's open. Setting it calls <see cref="OnOpened"/> / <see cref="OnClosed"/>.</summary>
    public bool Open
    {
      get => _open;
      set
      {
        if (_open == value) return;
        _open = value;
        if (value) OnOpened(); else OnClosed();
      }
    }

    public void Toggle() => Open = !Open;

    /// <summary>The main-menu button text when the window is closed. Default: the title.</summary>
    public virtual string MenuButtonLabel => Title;

    /// <summary>Draw the window's controls here. The title bar is already drawn.</summary>
    protected abstract void DrawContent();

    protected virtual void OnOpened() { }
    protected virtual void OnClosed() { }

    /// <summary>What the close "x" does. Default: close the window.</summary>
    protected virtual void OnCloseClicked() => Open = false;

    /// <summary>Show a cog button at the top left of the title bar (calls <see cref="OnCogClicked"/>).</summary>
    protected virtual bool HasCogButton => false;

    protected virtual void OnCogClicked() { }

    internal int WindowId;

    internal void Draw()
    {
      GUI.WindowFunction draw = id =>
      {
        // Unity runs this later, in its own window pass, so the catch must be in here.
        try
        {
          if (WindowChrome.TitleBar(Rect.width, HasCogButton, out bool cog)) OnCloseClicked();
          if (cog) OnCogClicked();
          DrawContent();
        }
        catch (Exception ex) when (!(ex is ExitGUIException))
        {
          // Type + message only: full exception text can crash this game's Mono (see Commands.Describe).
          MelonLogger.Error($"[TinyLib] Window '{Title}' failed to draw and was closed: {Commands.Describe(ex)}");
          OnCloseClicked(); // closes it (the main menu hides itself instead)
        }
      };
      Rect = FitHeight ? GUILayout.Window(WindowId, Rect, draw, Title) : GUI.Window(WindowId, Rect, draw, Title);
    }
  }
}
