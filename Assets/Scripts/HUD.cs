using System;
using DefaultNamespace;
using UnityEngine;
using UnityEngine.UIElements;

namespace UI
{
    public class HUD : MonoBehaviour
    {
        [SerializeField] private GameObject UIPanel;
        
        private Overseer _overseer;
        // private Colony _colony;
        private PanelRenderer _panelRenderer;
        private VisualElement _root;
        private VisualElement _mainContainer;
        private Label _stageLabel;
        private Label _technologyLabel;

        private void Awake()
        {
            _overseer = Overseer.Instance;
            // _colony = _overseer.Colony;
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
        }

        private void OnUIReload(PanelRenderer panelRenderer, VisualElement root, int version)
        {
            _root = root;

            _mainContainer = _root.Q<VisualElement>("MainContainer");
            _mainContainer.pickingMode = PickingMode.Ignore;
            
            _stageLabel = _root.Q<Label>("StageLabel");
            _technologyLabel = _root.Q<Label>("TechnologyLabel");
            
            if (_mainContainer == null)
                Debug.LogError("MainContainer not found!");

            if (_stageLabel == null)
                Debug.LogError("StageLabel not found!");

            if (_technologyLabel == null)
                Debug.LogError("TechnologyLabel not found!");
        }

        private void Update()
        {
            if (_overseer == null) return;

            if (_overseer.God != null && _stageLabel != null)
            {
                _stageLabel.text =
                    _overseer.God.tasksCompleted + "/" +
                    _overseer.God.NextStageThreshold + "(" +
                    _overseer.God.Stage + ")";
            }

            if (_overseer.Colony != null && _technologyLabel != null)
            {
                _technologyLabel.text =
                    _overseer.Colony.Progress + "/" +
                    _overseer.Colony.NextEraThreshold + "(" +
                    _overseer.Colony.Era + ")";
            }
        }
    }
}