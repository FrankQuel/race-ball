using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaceBall.StageTwo
{
    public sealed class BallCustomizationView : MonoBehaviour
    {
        private readonly Button[] cells = new Button[9];
        private readonly TMP_Text[] states = new TMP_Text[9];
        private readonly Image[] thumbnails = new Image[9], highlights = new Image[9];
        private BallPreview preview;
        private RaceCatalog.Skin[] skinData;
        private TMP_Text nameText, stateText, description, condition;
        private Button equip;
        private int selected;

        public void Build(RectTransform page, Action back)
        {
            skinData = RaceCatalog.Current.skins;
            RectTransform viewport = UiKit.Rect("Interactive 3D ball", page, -516, 44, 475, 475);
            var render = viewport.gameObject.AddComponent<RawImage>();
            render.raycastTarget = true;
            preview = viewport.gameObject.AddComponent<BallPreview>();
            preview.Initialize();

            var badge = UiKit.Image("Ball detail background", page, new Color(.022f, .07f, .126f, .84f));
            badge.rectTransform.anchoredPosition = new Vector2(-515, -278);
            badge.rectTransform.sizeDelta = new Vector2(542, 137);
            nameText = UiKit.Label("", page, -515, -225, 550, 59, 46, title: true);
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 34f;
            nameText.fontSizeMax = 46f;
            stateText = UiKit.Label("", page, -515, -278, 590, 37, 27, color: UiKit.Cyan);
            UiKit.Label("DRAG TO ROTATE", page, -515, -328, 590, 33, 23, color: UiKit.Subtle);
            description = UiKit.Label("", page, 277, -301, 906, 46, 28);
            condition = UiKit.Label("", page, 277, -350, 906, 42, 26, color: UiKit.Amber);

            for (int i = 0; i < cells.Length; i++)
            {
                int id = i;
                float x = 18 + i % 3 * 258;
                float y = 264 - (i / 3) * 181;
                cells[i] = UiKit.Button("", page, x, y, 221, 164, () => Select(id));
                var tile = cells[i].transform;
                var shimmer = UiKit.Image("Selected stroke", tile, UiKit.Cyan);
                shimmer.rectTransform.anchorMin = new Vector2(0, 1);
                shimmer.rectTransform.anchorMax = new Vector2(1, 1);
                shimmer.rectTransform.sizeDelta = new Vector2(0, 4);
                highlights[i] = shimmer;
                thumbnails[i] = UiKit.Image("Ball portrait", tile, Color.white, skinData[i].thumbnail);
                thumbnails[i].rectTransform.anchoredPosition = new Vector2(0, 15);
                thumbnails[i].rectTransform.sizeDelta = new Vector2(147, 147);
                states[i] = UiKit.Label("", tile, 0, -59, 210, 31, 21, color: UiKit.Subtle);
                RectTransform lockIcon = LockIcon(tile);
                lockIcon.gameObject.SetActive(!RaceSave.IsUnlocked(i));
            }

            UiKit.Button("BACK", page, -708, -446, 230, 66, back);
            equip = UiKit.Button("EQUIP", page, 532, -445, 296, 66, Equip, true);
            Select(RaceSave.Data.equipped);
            MenuFocus.OnNavigation(cells[selected]);
        }

        private static RectTransform LockIcon(Transform tile)
        {
            RectTransform root = UiKit.Rect("Locked indicator", tile, 84, 54, 29, 29);
            var shackle = UiKit.Image("Shackle", root, UiKit.Amber);
            shackle.rectTransform.sizeDelta = new Vector2(14, 19);
            shackle.rectTransform.anchoredPosition = new Vector2(0, 5);
            var hollow = UiKit.Image("Shackle opening", root, UiKit.Ink);
            hollow.rectTransform.sizeDelta = new Vector2(8, 13);
            hollow.rectTransform.anchoredPosition = new Vector2(0, 4);
            var body = UiKit.Image("Lock body", root, UiKit.Amber);
            body.rectTransform.sizeDelta = new Vector2(22, 14);
            body.rectTransform.anchoredPosition = new Vector2(0, -3);
            return root;
        }

        private void Select(int id)
        {
            selected = id;
            RaceCatalog.Skin skin = skinData[id];
            nameText.text = skin.title.ToUpperInvariant();
            description.text = skin.description;
            condition.text = skin.requirement;
            preview.Show(skin.visual);
            Refresh();
        }

        private void Equip()
        {
            if (RaceSave.Equip(selected)) Refresh();
        }

        private void Refresh()
        {
            bool canEquip = RaceSave.IsUnlocked(selected);
            equip.interactable = canEquip && selected != RaceSave.Data.equipped;
            UiKit.PaintLabel(equip, selected == RaceSave.Data.equipped ? "EQUIPPED" : canEquip ? "EQUIP" : "LOCKED");
            stateText.text = selected == RaceSave.Data.equipped ? "EQUIPPED" : canEquip ? "UNLOCKED  /  SELECTED" : "LOCKED  /  SELECTED";
            for (int i = 0; i < cells.Length; i++)
            {
                bool unlocked = RaceSave.IsUnlocked(i);
                states[i].text = i == RaceSave.Data.equipped ? "EQUIPPED" : !unlocked ? "LOCKED" : "UNLOCKED";
                thumbnails[i].color = unlocked || i == selected ? Color.white : new Color(.64f, .68f, .73f);
                highlights[i].enabled = i == selected;
            }
        }
    }
}
