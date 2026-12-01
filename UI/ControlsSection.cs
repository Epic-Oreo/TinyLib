using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// The Controls part of the Settings window (TinyLib.Controls). Kept apart from Controls so that class has no
  /// IMGUI types and loads outside the game (Tests/SelfTest.cs).
  /// </summary>
  internal static class ControlsSection
  {
    private static readonly ScrollList SettingsList = new ScrollList();
    private const float SettingsListHeight = 260f; // the Settings window fits its content, so the list needs its own height

    /// <summary>The Controls part of the Settings window: a scrolling list, per mod, of each control with its two key buttons.</summary>
    internal static void Draw()
    {
      if (Controls.List.Count == 0)
      {
        GUILayout.Label("No mod has registered controls.", TinyUI.SmallLabel);
        return;
      }
      GUILayout.Label(Controls.Capturing != null ? "Press a key (Esc cancels, Backspace clears)." : "Click a key to change it. Saved in " + Controls.FilePath + ".", TinyUI.SmallLabel);
      GUILayout.BeginVertical(GUILayout.Height(SettingsListHeight));
      SettingsList.Begin();
      foreach (var group in Controls.List.GroupBy(c => c.Mod))
      {
        GUILayout.Label(group.Key, TinyUI.SmallLabel);
        foreach (var c in group)
        {
          // Name on its own line, then the buttons across the full width: the game skin's font is big.
          GUILayout.Label(c.Name);
          GUILayout.BeginHorizontal();
          KeyButton(c, 0, c.Key);
          KeyButton(c, 1, c.Alt);
          if (GUILayout.Button("Reset", NoWrapButton, GUILayout.ExpandWidth(false))) { Controls.CancelCapture(); Controls.ResetToDefault(c); }
          GUILayout.EndHorizontal();
          var clash = Controls.ClashesWith(c).FirstOrDefault();
          if (clash != null) GUILayout.Label("   also used by " + clash.Mod + ": " + clash.Name, TinyUI.SmallLabel);
        }
      }
      SettingsList.End();
      GUILayout.EndVertical();
    }

    private static GUIStyle _noWrapButton;
    private static GUISkin _noWrapFor;

    /// <summary>The skin's button without word wrap (rebuilt when the menu style changes).</summary>
    private static GUIStyle NoWrapButton
    {
      get
      {
        if (_noWrapButton == null || _noWrapFor != GUI.skin)
        {
          _noWrapFor = GUI.skin;
          _noWrapButton = new GUIStyle(GUI.skin.button) { wordWrap = false, clipping = TextClipping.Clip };
        }
        return _noWrapButton;
      }
    }

    private static void KeyButton(Control c, int slot, KeyCode k)
    {
      bool waiting = Controls.Capturing == c && Controls.CapturingSlot == slot;
      string text = waiting ? "..." : k == KeyCode.None ? "none" : Controls.KeyName(k); // not "-": that's the Minus key
      if (GUILayout.Button(text, NoWrapButton, GUILayout.MinWidth(40), GUILayout.ExpandWidth(true)))
      {
        if (waiting) Controls.CancelCapture();
        else Controls.StartCapture(c, slot);
      }
    }
  }
}
