// void setup_catppuccin_mocha_theme() {
//     ImGuiStyle& style = ImGui::GetStyle();
//     ImVec4* colors = style.Colors;
//
//     // Catppuccin Mocha Palette
//     // --------------------------------------------------------
//     const ImVec4 base       = ImVec4(0.117f, 0.117f, 0.172f, 1.0f); // #1e1e2e
//     const ImVec4 mantle     = ImVec4(0.109f, 0.109f, 0.156f, 1.0f); // #181825
//     const ImVec4 surface0   = ImVec4(0.200f, 0.207f, 0.286f, 1.0f); // #313244
//     const ImVec4 surface1   = ImVec4(0.247f, 0.254f, 0.337f, 1.0f); // #3f4056
//     const ImVec4 surface2   = ImVec4(0.290f, 0.301f, 0.388f, 1.0f); // #4a4d63
//     const ImVec4 overlay0   = ImVec4(0.396f, 0.403f, 0.486f, 1.0f); // #65677c
//     const ImVec4 overlay2   = ImVec4(0.576f, 0.584f, 0.654f, 1.0f); // #9399b2
//     const ImVec4 text       = ImVec4(0.803f, 0.815f, 0.878f, 1.0f); // #cdd6f4
//     const ImVec4 subtext0   = ImVec4(0.639f, 0.658f, 0.764f, 1.0f); // #a3a8c3
//     const ImVec4 mauve      = ImVec4(0.796f, 0.698f, 0.972f, 1.0f); // #cba6f7
//     const ImVec4 peach      = ImVec4(0.980f, 0.709f, 0.572f, 1.0f); // #fab387
//     const ImVec4 yellow     = ImVec4(0.980f, 0.913f, 0.596f, 1.0f); // #f9e2af
//     const ImVec4 green      = ImVec4(0.650f, 0.890f, 0.631f, 1.0f); // #a6e3a1
//     const ImVec4 teal       = ImVec4(0.580f, 0.886f, 0.819f, 1.0f); // #94e2d5
//     const ImVec4 sapphire   = ImVec4(0.458f, 0.784f, 0.878f, 1.0f); // #74c7ec
//     const ImVec4 blue       = ImVec4(0.533f, 0.698f, 0.976f, 1.0f); // #89b4fa
//     const ImVec4 lavender   = ImVec4(0.709f, 0.764f, 0.980f, 1.0f); // #b4befe
//
//     // Main window and backgrounds
//     colors[ImGuiCol_WindowBg]             = base;
//     colors[ImGuiCol_ChildBg]              = base;
//     colors[ImGuiCol_PopupBg]              = surface0;
//     colors[ImGuiCol_Border]               = surface1;
//     colors[ImGuiCol_BorderShadow]         = ImVec4(0.0f, 0.0f, 0.0f, 0.0f);
//     colors[ImGuiCol_FrameBg]              = surface0;
//     colors[ImGuiCol_FrameBgHovered]       = surface1;
//     colors[ImGuiCol_FrameBgActive]        = surface2;
//     colors[ImGuiCol_TitleBg]              = mantle;
//     colors[ImGuiCol_TitleBgActive]        = surface0;
//     colors[ImGuiCol_TitleBgCollapsed]     = mantle;
//     colors[ImGuiCol_MenuBarBg]            = mantle;
//     colors[ImGuiCol_ScrollbarBg]          = surface0;
//     colors[ImGuiCol_ScrollbarGrab]        = surface2;
//     colors[ImGuiCol_ScrollbarGrabHovered] = overlay0;
//     colors[ImGuiCol_ScrollbarGrabActive]  = overlay2;
//     colors[ImGuiCol_CheckMark]            = green;
//     colors[ImGuiCol_SliderGrab]           = sapphire;
//     colors[ImGuiCol_SliderGrabActive]     = blue;
//     colors[ImGuiCol_Button]               = surface0;
//     colors[ImGuiCol_ButtonHovered]        = surface1;
//     colors[ImGuiCol_ButtonActive]         = surface2;
//     colors[ImGuiCol_Header]               = surface0;
//     colors[ImGuiCol_HeaderHovered]        = surface1;
//     colors[ImGuiCol_HeaderActive]         = surface2;
//     colors[ImGuiCol_Separator]            = surface1;
//     colors[ImGuiCol_SeparatorHovered]     = mauve;
//     colors[ImGuiCol_SeparatorActive]      = mauve;
//     colors[ImGuiCol_ResizeGrip]           = surface2;
//     colors[ImGuiCol_ResizeGripHovered]    = mauve;
//     colors[ImGuiCol_ResizeGripActive]     = mauve;
//     colors[ImGuiCol_Tab]                  = surface0;
//     colors[ImGuiCol_TabHovered]           = surface2;
//     colors[ImGuiCol_TabActive]            = surface1;
//     colors[ImGuiCol_TabUnfocused]         = surface0;
//     colors[ImGuiCol_TabUnfocusedActive]   = surface1;
//     colors[ImGuiCol_DockingPreview]       = sapphire;
//     colors[ImGuiCol_DockingEmptyBg]       = base;
//     colors[ImGuiCol_PlotLines]            = blue;
//     colors[ImGuiCol_PlotLinesHovered]     = peach;
//     colors[ImGuiCol_PlotHistogram]        = teal;
//     colors[ImGuiCol_PlotHistogramHovered] = green;
//     colors[ImGuiCol_TableHeaderBg]        = surface0;
//     colors[ImGuiCol_TableBorderStrong]    = surface1;
//     colors[ImGuiCol_TableBorderLight]     = surface0;
//     colors[ImGuiCol_TableRowBg]           = ImVec4(0.0f, 0.0f, 0.0f, 0.0f);
//     colors[ImGuiCol_TableRowBgAlt]        = ImVec4(1.0f, 1.0f, 1.0f, 0.06f);
//     colors[ImGuiCol_TextSelectedBg]       = surface2;
//     colors[ImGuiCol_DragDropTarget]       = yellow;
//     colors[ImGuiCol_NavHighlight]         = lavender;
//     colors[ImGuiCol_NavWindowingHighlight]= ImVec4(1.0f, 1.0f, 1.0f, 0.7f);
//     colors[ImGuiCol_NavWindowingDimBg]    = ImVec4(0.8f, 0.8f, 0.8f, 0.2f);
//     colors[ImGuiCol_ModalWindowDimBg]     = ImVec4(0.0f, 0.0f, 0.0f, 0.35f);
//     colors[ImGuiCol_Text]                 = text;
//     colors[ImGuiCol_TextDisabled]         = subtext0;
//
//     // Rounded corners
//     style.WindowRounding    = 6.0f;
//     style.ChildRounding     = 6.0f;
//     style.FrameRounding     = 4.0f;
//     style.PopupRounding     = 4.0f;
//     style.ScrollbarRounding = 9.0f;
//     style.GrabRounding      = 4.0f;
//     style.TabRounding       = 4.0f;
//
//     // Padding and spacing
//     style.WindowPadding     = ImVec2(8.0f, 8.0f);
//     style.FramePadding      = ImVec2(5.0f, 3.0f);
//     style.ItemSpacing       = ImVec2(8.0f, 4.0f);
//     style.ItemInnerSpacing  = ImVec2(4.0f, 4.0f);
//     style.IndentSpacing     = 21.0f;
//     style.ScrollbarSize     = 14.0f;
//     style.GrabMinSize       = 10.0f;
//
//     // Borders
//     style.WindowBorderSize  = 1.0f;
//     style.ChildBorderSize   = 1.0f;
//     style.PopupBorderSize   = 1.0f;
//     style.FrameBorderSize   = 0.0f;
//     style.TabBorderSize     = 0.0f;
// }

using UnityEngine;

namespace TinyLib.UI
{
    /// <summary>The "Dark" menu style: Catppuccin Mocha colours, flat boxes.</summary>
    internal static class DarkSkin
    {
        private static GUISkin TinySkin;

        public static GUISkin Get()
        {
            InitializeSkin();
            return TinySkin;
        }
        private static Vector4 baseColor       = new Vector4(0.117f, 0.117f, 0.172f, 1.0f); // #1e1e2e
        private static Vector4 mantleColor     = new Vector4(0.109f, 0.109f, 0.156f, 1.0f); // #181825
        private static Vector4 surface0Color   = new Vector4(0.200f, 0.207f, 0.286f, 1.0f); // #313244
        private static Vector4 surface1Color   = new Vector4(0.247f, 0.254f, 0.337f, 1.0f); // #3f4056
        private static Vector4 surface2Color   = new Vector4(0.290f, 0.301f, 0.388f, 1.0f); // #4a4d63
        private static Vector4 overlay0Color   = new Vector4(0.396f, 0.403f, 0.486f, 1.0f); // #65677c
        private static Vector4 overlay2Color   = new Vector4(0.576f, 0.584f, 0.654f, 1.0f); // #9399b2
        private static Vector4 textColor       = new Vector4(0.803f, 0.815f, 0.878f, 1.0f); // #cdd6f4
        private static Vector4 subtext0Color   = new Vector4(0.639f, 0.658f, 0.764f, 1.0f); // #a3a8c3
        private static Vector4 mauveColor      = new Vector4(0.796f, 0.698f, 0.972f, 1.0f); // #cba6f7
        private static Vector4 peachColor      = new Vector4(0.980f, 0.709f, 0.572f, 1.0f); // #fab387
        private static Vector4 yellowColor     = new Vector4(0.980f, 0.913f, 0.596f, 1.0f); // #f9e2af
        private static Vector4 greenColor      = new Vector4(0.650f, 0.890f, 0.631f, 1.0f); // #a6e3a1
        private static Vector4 tealColor       = new Vector4(0.580f, 0.886f, 0.819f, 1.0f); // #94e2d5
        private static Vector4 sapphireColor   = new Vector4(0.458f, 0.784f, 0.878f, 1.0f); // #74c7ec
        private static Vector4 blueColor       = new Vector4(0.533f, 0.698f, 0.976f, 1.0f); // #89b4fa
        private static Vector4 lavenderColor   = new Vector4(0.709f, 0.764f, 0.980f, 1.0f); // #b4befe
        
        private static void InitializeSkin()
        {
            if (TinySkin != null)
            {
                return;
            }

            TinySkin = ScriptableObject.CreateInstance<GUISkin>();
            TinySkin.name = "TinyLib Dark (Catppuccin Mocha)";
            TinySkin.hideFlags = HideFlags.DontUnloadUnusedAsset;

            TinySkin.box = CreateStyle(baseColor, textColor, 6, 8, 8);
            TinySkin.button = CreateStyle(surface0Color, textColor, 4, 5, 3);
            SetStateColors(TinySkin.button, surface1Color, surface2Color, lavenderColor);
            TinySkin.label = CreateStyle(baseColor, textColor, 0, 0, 0);
            TinySkin.textField = CreateStyle(surface0Color, textColor, 4, 5, 3);
            SetStateColors(TinySkin.textField, surface1Color, surface2Color, blueColor);
            TinySkin.textArea = CreateStyle(surface0Color, textColor, 4, 5, 3);
            SetStateColors(TinySkin.textArea, surface1Color, surface2Color, blueColor);
            TinySkin.toggle = CreateStyle(surface0Color, textColor, 4, 5, 3);
            SetStateColors(TinySkin.toggle, surface1Color, surface2Color, greenColor);
            TinySkin.window = CreateStyle(mantleColor, textColor, 6, 8, 8);
            TinySkin.horizontalSlider = CreateStyle(surface0Color, textColor, 4, 0, 0);
            TinySkin.horizontalSliderThumb = CreateStyle(sapphireColor, textColor, 4, 0, 0);
            TinySkin.verticalSlider = CreateStyle(surface0Color, textColor, 4, 0, 0);
            TinySkin.verticalSliderThumb = CreateStyle(sapphireColor, textColor, 4, 0, 0);
            TinySkin.horizontalScrollbar = CreateStyle(surface0Color, textColor, 9, 0, 0);
            TinySkin.horizontalScrollbarThumb = CreateStyle(surface2Color, textColor, 4, 0, 0);
            TinySkin.horizontalScrollbarLeftButton = CreateStyle(surface0Color, textColor, 4, 0, 0);
            TinySkin.horizontalScrollbarRightButton = CreateStyle(surface0Color, textColor, 4, 0, 0);
            TinySkin.verticalScrollbar = CreateStyle(surface0Color, textColor, 9, 0, 0);
            TinySkin.verticalScrollbarThumb = CreateStyle(surface2Color, textColor, 4, 0, 0);
            TinySkin.verticalScrollbarUpButton = CreateStyle(surface0Color, textColor, 4, 0, 0);
            TinySkin.verticalScrollbarDownButton = CreateStyle(surface0Color, textColor, 4, 0, 0);

            TinySkin.customStyles = new[]
            {
                CreateStyle(surface0Color, textColor, 4, 5, 3),
                CreateStyle(surface0Color, textColor, 4, 5, 3),
                CreateStyle(surface1Color, textColor, 4, 5, 3)
            };

            TinySkin.settings.selectionColor = sapphireColor;
            TinySkin.settings.cursorColor = textColor;
            TinySkin.settings.cursorFlashSpeed = 0.5f;
        }

        private static GUIStyle CreateStyle(Vector4 backgroundColor, Vector4 foregroundColor,
            int rounding, int horizontalPadding, int verticalPadding)
        {
            GUIStyle style = new GUIStyle
            {
                normal = CreateState(backgroundColor, foregroundColor),
                hover = CreateState(backgroundColor, foregroundColor),
                active = CreateState(backgroundColor, foregroundColor),
                focused = CreateState(backgroundColor, foregroundColor),
                onNormal = CreateState(backgroundColor, foregroundColor),
                onHover = CreateState(backgroundColor, foregroundColor),
                onActive = CreateState(backgroundColor, foregroundColor),
                onFocused = CreateState(backgroundColor, foregroundColor),
                padding = new RectOffset(horizontalPadding, horizontalPadding, verticalPadding, verticalPadding),
                border = new RectOffset(rounding, rounding, rounding, rounding),
                margin = new RectOffset(0, 0, 0, 0),
                overflow = new RectOffset(0, 0, 0, 0),
                wordWrap = true
            };

            return style;
        }

        private static GUIStyleState CreateState(Vector4 backgroundColor, Vector4 foregroundColor)
        {
            return new GUIStyleState
            {
                background = CreateTexture(backgroundColor),
                textColor = foregroundColor
            };
        }

        private static Texture2D CreateTexture(Vector4 color)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            texture.name = "TinyT GUI color";
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private static void SetStateColors(GUIStyle style, Vector4 hoverColor,
            Vector4 activeColor, Vector4 focusedColor)
        {
            style.hover.background = CreateTexture(hoverColor);
            style.active.background = CreateTexture(activeColor);
            style.focused.background = CreateTexture(focusedColor);
            style.onHover.background = CreateTexture(hoverColor);
            style.onActive.background = CreateTexture(activeColor);
            style.onFocused.background = CreateTexture(focusedColor);
        }
    }
}