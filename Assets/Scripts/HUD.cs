using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace UI
{
    // 1080x1920 portrait HUD. Taps on the spell button/list are resolved here by picking the panel
    // directly, so they do not depend on the scene's EventSystem; IsOverUI keeps them out of the world.
    public class HUD : MonoBehaviour
    {
        [SerializeField] private GameObject UIPanel;

        private Overseer _overseer;
        private PanelRenderer _panelRenderer;
        private VisualElement _root;
        private Label _stageLabel;
        private Label _infoLabel;
        private Label _resultLabel;
        private Label _manaLabel;
        private VisualElement _manaFill;
        private VisualElement _spellButton;
        private VisualElement _spellList;
        private VisualElement _holdBar;
        private VisualElement _holdFill;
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

            _stageLabel = root.Q<Label>("StageLabel");
            _infoLabel = root.Q<Label>("TechnologyLabel");
            _resultLabel = root.Q<Label>("ResultLabel");
            _manaLabel = root.Q<Label>("ManaLabel");
            _manaFill = root.Q<VisualElement>("ManaFill");
            _spellButton = root.Q<VisualElement>("SpellButton");
            _spellList = root.Q<VisualElement>("SpellList");
            _holdBar = root.Q<VisualElement>("HoldBar");
            _holdFill = root.Q<VisualElement>("HoldFill");

            if (_spellButton == null || _spellList == null || _manaFill == null || _holdFill == null)
                Debug.LogError("HUD: Main.uxml is missing required elements.");

            // Only the spell button and its items take taps; everything else lets them through to the world
            foreach (VisualElement element in root.Query<VisualElement>().ToList())
                element.pickingMode = PickingMode.Ignore;

            if (_spellButton != null) _spellButton.pickingMode = PickingMode.Position;

            BuildSpellList();
            SetListOpen(false);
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

        // True when a screen position is on the spell button or a spell entry
        public bool IsOverUI(Vector2 screen)
        {
            return PickAt(screen) != null;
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

            HandleTap();

            EldritchGod god = _overseer.God;
            Colony colony = _overseer.Colony;

            if (_stageLabel != null)
            {
                _stageLabel.text = god == null
                    ? ""
                    : $"Stage {Mathf.Min(god.Stage, god.FinalStage - 1)}   {god.Eaten}/{god.Required}";
            }

            if (_infoLabel != null)
            {
                if (god == null)
                {
                    _infoLabel.text = "";
                }
                else
                {
                    int seconds = Mathf.FloorToInt(colony.Elapsed);
                    _infoLabel.text = $"HP {god.Health}/{god.MaxHealth}   {seconds / 60}:{seconds % 60:00}";
                }
            }

            if (_resultLabel != null)
            {
                _resultLabel.text = colony.State switch
                {
                    Colony.Phase.Waiting => "Tap a surface to summon your god",
                    Colony.Phase.Won => "Your god has ascended!",
                    Colony.Phase.Lost => "Your god has fallen",
                    _ => ""
                };
            }

            if (_spells != null)
            {
                if (_manaFill != null) _manaFill.style.width = Length.Percent(100f * _spells.Mana / _spells.MaxMana);
                if (_manaLabel != null) _manaLabel.text = $"Mana {Mathf.FloorToInt(_spells.Mana)}/{Mathf.FloorToInt(_spells.MaxMana)}";

                for (int i = 0; i < _spellItems.Count; i++)
                    _spellItems[i].EnableInClassList("unaffordable", _spells.Mana < _spells.Spells[i].manaCost);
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
