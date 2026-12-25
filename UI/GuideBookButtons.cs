using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib.UI
{
  /// <summary>
  /// "Guide Book" buttons on the game's title screen (between Settings and Exit Game) and Esc pause
  /// menu (under Controls). Each is a copy of that menu's Settings button.
  /// </summary>
  internal static class GuideBookButtons
  {
    private static Manager _doneFor;

    /// <summary>Every frame. Adds the buttons once per Manager: the game makes new menus on a scene reload.</summary>
    internal static void Update()
    {
      Manager manager = Manager.instance;
      if (manager == null || ReferenceEquals(manager, _doneFor)) return;
      _doneFor = manager;
      Try("title screen", () => AddToTitleScreen(manager.canvas_MainMenu.transform));
      Try("pause menu", () => AddToPauseMenu((RectTransform)manager.canvas_PauseMenu.transform));
    }

    private static void AddToTitleScreen(Transform menu)
    {
      RectTransform settings = Child(menu, "SettingsButton"), exit = Child(menu, "ExitGameButton");
      Vector2 at = exit.anchoredPosition;
      float step = settings.anchoredPosition.y - at.y;
      AddButton(settings, at);
      exit.anchoredPosition = at - new Vector2(0f, step);
    }

    private static void AddToPauseMenu(RectTransform menu)
    {
      RectTransform panel = Child(menu, "Background");
      RectTransform settings = Child(panel, "SettingsButton"), controls = Child(panel, "ControlsButton");
      RectTransform save = Child(panel, "Save Button"), lastSaved = Child(panel, "LastSavedText");
      float step = settings.anchoredPosition.y - controls.anchoredPosition.y;
      var down = new Vector2(0f, -step);

      // The panel is full, so make it taller. The quit buttons hang from its bottom edge and follow it;
      // Save hangs from the top, and the "last saved" text stretches with the panel.
      menu.sizeDelta -= down;
      panel.sizeDelta -= down;
      save.anchoredPosition += down;
      lastSaved.sizeDelta += down;
      lastSaved.anchoredPosition += down / 2f;
      AddButton(settings, controls.anchoredPosition + down);
    }

    private static void AddButton(RectTransform settings, Vector2 at)
    {
      RectTransform copy = Object.Instantiate(settings, settings.parent, false);
      copy.name = "TinyLib Guide Book Button";
      copy.anchoredPosition = at;
      foreach (var translator in copy.GetComponentsInChildren<Translator>(true)) Object.DestroyImmediate(translator); // it would write "Settings" back
      if (copy.GetComponent<ButtonHover>() is ButtonHover hover) hover.hoverText = "";
      copy.GetComponentInChildren<TMP_Text>(true).text = "Guide Book";
      var button = copy.GetComponent<Button>();
      button.onClick = new Button.ButtonClickedEvent(); // drops the scene's "open settings"
      button.onClick.AddListener(() => TinyUI.Guide.Toggle());
    }

    private static RectTransform Child(Transform parent, string name) =>
      parent.Find(name) as RectTransform ?? throw new InvalidOperationException($"'{name}' not found in '{parent.name}'");

    private static void Try(string where, Action add)
    {
      try { add(); }
      catch (Exception ex) { Internal.Diag.Warning($"Couldn't add the Guide Book button to the {where}: {Commands.Describe(ex)}"); }
    }
  }
}
