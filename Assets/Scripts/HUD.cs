using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;

namespace UI
{
    // 1080x1920 portrait HUD. Taps on the spell button/list are resolved here by picking the panel
    // directly, so they do not depend on the scene's EventSystem; IsOverUI keeps them out of the world.
    public class HUD : MonoBehaviour
    {
        [SerializeField] private GameObject UIPanel;

        [Header("Icons")]
        [SerializeField] private Sprite victimIcon;
        [SerializeField] private Sprite healthIcon;
        [SerializeField] private Sprite manaIcon;
        [SerializeField] private Sprite spellbookIcon;

        private Overseer _overseer;
        private PanelRenderer _panelRenderer;
        private VisualElement _root;
        private Label _victimLabel;
        private Label _healthLabel;
        private Label _resultLabel;
        private Label _manaLabel;
        private VisualElement _spellButton;
        private VisualElement _spellList;
        private VisualElement _holdBar;
        private VisualElement _holdFill;
        private VisualElement _endOverlay;
        private Label _endMessage;
        private VisualElement _playAgainButton;
        private VisualElement _exitButton;
        private VisualElement _pressedButton;
        private Font _appliedFont;
        private readonly List<VisualElement> _spellItems = new List<VisualElement>();
        private bool _listOpen;
        private SpellCaster _spells;

        private void Awake()
        {
            _overseer = Overseer.Instance;
        }

        private void OnEnable()
        {
            _panelRenderer = UIPanel.GetComponent<PanelRenderer>();
            _panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        private void OnDisable()
        {
            if (_panelRenderer != null)
                _panelRenderer.UnregisterUIReloadCallback(OnUIReload);

            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (_spells == null) return;
            _spells.SelectionChanged -= RefreshSelection;
            _spells.NotEnoughMana -= FlashMana;
            _spells = null;
        }

        private void OnUIReload(PanelRenderer panelRenderer, VisualElement root, int version)
        {
            _root = root;

            _victimLabel = root.Q<Label>("VictimLabel");
            _healthLabel = root.Q<Label>("HealthLabel");
            _resultLabel = root.Q<Label>("ResultLabel");
            _manaLabel = root.Q<Label>("ManaLabel");
            _spellButton = root.Q<VisualElement>("SpellButton");
            _spellList = root.Q<VisualElement>("SpellList");
            _holdBar = root.Q<VisualElement>("HoldBar");
            _holdFill = root.Q<VisualElement>("HoldFill");
            _endOverlay = root.Q<VisualElement>("EndOverlay");
            _endMessage = root.Q<Label>("EndMessage");
            _playAgainButton = root.Q<VisualElement>("PlayAgainButton");
            _exitButton = root.Q<VisualElement>("ExitButton");
            _pressedButton = null;
            _appliedFont = null;

            if (_spellButton == null || _spellList == null || _holdFill == null || _endOverlay == null)
                Debug.LogError("HUD: Main.uxml is missing required elements.");

            // Only buttons and spell entries take taps; everything else lets them through to the world
            foreach (VisualElement element in root.Query<VisualElement>().ToList())
                element.pickingMode = PickingMode.Ignore;

            if (_spellButton != null) _spellButton.pickingMode = PickingMode.Position;
            if (_playAgainButton != null) _playAgainButton.pickingMode = PickingMode.Position;
            if (_exitButton != null) _exitButton.pickingMode = PickingMode.Position;

            SetIcon(root, "VictimIcon", victimIcon);
            SetIcon(root, "HealthIcon", healthIcon);
            SetIcon(root, "ManaIcon", manaIcon);
            SetIcon(root, "SpellButtonIcon", spellbookIcon);

            BuildSpellList();
            SetListOpen(false);
        }

        private static void SetIcon(VisualElement root, string elementName, Sprite sprite)
        {
            VisualElement element = root.Q<VisualElement>(elementName);
            if (element != null && sprite != null) element.style.backgroundImage = new StyleBackground(sprite);
        }

        private void BuildSpellList()
        {
            Unsubscribe();
            _spellItems.Clear();
            if (_spellList == null) return;
            _spellList.Clear();

            if (_overseer == null) _overseer = Overseer.Instance;
            _spells = _overseer != null ? _overseer.Spells : null;
            if (_spells == null) return;

            for (int i = 0; i < _spells.Spells.Count; i++)
            {
                Spell spell = _spells.Spells[i];

                var item = new VisualElement { name = "Spell" + i, userData = i };
                item.AddToClassList("spell-item");
                item.pickingMode = PickingMode.Position;

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("spell-icon");
                if (spell.icon != null) icon.style.backgroundImage = new StyleBackground(spell.icon);
                else icon.style.backgroundColor = spell.iconColor;
                item.Add(icon);

                var label = new Label(spell.displayName) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("spell-name");
                item.Add(label);

                var cost = new Label(spell.manaCost.ToString()) { pickingMode = PickingMode.Ignore };
                cost.AddToClassList("spell-cost");
                item.Add(cost);

                _spellList.Add(item);
                _spellItems.Add(item);
            }

            _spells.SelectionChanged += RefreshSelection;
            _spells.NotEnoughMana += FlashMana;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            for (int i = 0; i < _spellItems.Count; i++)
                _spellItems[i].EnableInClassList("selected", _spells != null && _spells.SelectedIndex == i);
        }

        private void FlashMana()
        {
            if (_manaLabel == null) return;

            _manaLabel.style.color = new Color(1f, 0.35f, 0.35f);
            _manaLabel.schedule.Execute(() => _manaLabel.style.color = StyleKeyword.Null).StartingIn(350);
        }

        private void SetListOpen(bool open)
        {
            _listOpen = open;
            if (_spellList != null) _spellList.EnableInClassList("open", open);
            if (_spellButton != null) _spellButton.EnableInClassList("open", open);

            // Closing the list also drops the current selection
            if (!open && _spells != null) _spells.Deselect();
        }

        private VisualElement PickAt(Vector2 screen)
        {
            if (_root == null || _root.panel == null) return null;

            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return _root.panel.Pick(panelPos);
        }

        // True when a screen position is on a button or a spell entry
        public bool IsOverUI(Vector2 screen)
        {
            return PickAt(screen) != null;
        }

        // The font is inherited by every text in the tree; it is set on the Overseer
        private void ApplyFont()
        {
            Font font = _overseer.UIFont;
            if (font == null || font == _appliedFont) return;

            _appliedFont = font;
            _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));
        }

        private void UpdateEndPanel(Colony colony)
        {
            if (_endOverlay == null) return;

            bool over = colony.GameOver;
            if (over && !_endOverlay.ClassListContains("visible")) SetListOpen(false);
            _endOverlay.EnableInClassList("visible", over);

            if (over && _endMessage != null)
            {
                _endMessage.text = colony.State == Colony.Phase.Won
                    ? "Congratulations! Your God has consumed the world!"
                    : "Your God has been defeated...";
            }
        }

        // End panel buttons act when the finger is lifted over the button it went down on
        private void HandleEndButtons()
        {
            var pointer = Pointer.current;
            if (pointer == null) return;

            if (pointer.press.wasPressedThisFrame)
            {
                VisualElement hit = PickAt(pointer.position.ReadValue());
                if (hit != null && (hit == _playAgainButton || hit == _exitButton))
                {
                    _pressedButton = hit;
                    hit.AddToClassList("pressed");
                }
            }

            if (_pressedButton == null || !pointer.press.wasReleasedThisFrame) return;

            VisualElement button = _pressedButton;
            _pressedButton = null;
            button.RemoveFromClassList("pressed");
            if (PickAt(pointer.position.ReadValue()) != button) return;

            if (button == _playAgainButton) Restart();
            else Quit();
        }

        private static void Restart()
        {
            // AR subsystems outlive scenes, so they are recreated around the load: the new session starts with no
            // old surfaces, and in the Editor the simulated room (unloaded with the scene) is built again
            LoaderUtility.Deinitialize();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            LoaderUtility.Initialize();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void HandleTap()
        {
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame) return;

            VisualElement hit = PickAt(pointer.position.ReadValue());
            if (hit == null) return;

            if (hit == _spellButton)
                SetListOpen(!_listOpen);
            else if (hit.userData is int index && _spells != null)
                _spells.Toggle(index);
        }

        private void Update()
        {
            if (_overseer == null) _overseer = Overseer.Instance;
            if (_overseer == null || _root == null) return;

            // The spell list is built on the first UI load, which may happen before the Overseer exists
            if (_spells == null && _overseer.Spells != null) BuildSpellList();

            EldritchGod god = _overseer.God;
            Colony colony = _overseer.Colony;

            ApplyFont();
            UpdateEndPanel(colony);
            if (colony.GameOver) HandleEndButtons();
            else HandleTap();

            if (_victimLabel != null)
                _victimLabel.text = god == null ? "0/0" : $"{god.Eaten}/{god.Required}";

            if (_healthLabel != null)
                _healthLabel.text = god == null ? "0/0" : $"{god.Health}/{god.MaxHealth}";

            if (_resultLabel != null)
            {
                _resultLabel.text = colony.State switch
                {
                    Colony.Phase.Waiting => "Tap a surface to summon your god",
                    _ => ""
                };
            }

            if (_spells != null)
            {
                if (_manaLabel != null) _manaLabel.text = $"{Mathf.FloorToInt(_spells.Mana)}/{Mathf.FloorToInt(_spells.MaxMana)}";

                for (int i = 0; i < _spellItems.Count; i++)
                {
                    Spell spell = _spells.Spells[i];
                    bool locked = !_spells.IsUnlocked(i);

                    _spellItems[i].EnableInClassList("locked", locked);
                    _spellItems[i].EnableInClassList("unaffordable", !locked && _spells.Mana < spell.manaCost);

                    Label cost = _spellItems[i].Q<Label>(className: "spell-cost");
                    if (cost != null) cost.text = locked ? "" : spell.manaCost.ToString();
                }
            }

            SlingshotInput sling = _overseer.Slingshot;
            if (_holdBar != null && sling != null)
            {
                _holdBar.EnableInClassList("visible", sling.IsAiming);
                if (_holdFill != null) _holdFill.style.width = Length.Percent(100f * sling.HoldProgress);
            }
        }
    }
}
