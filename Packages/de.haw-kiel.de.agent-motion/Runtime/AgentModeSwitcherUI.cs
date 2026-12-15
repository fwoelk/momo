using System;
using UnityEngine;
using UnityEngine.UI;

namespace AgentMotion
{
    /// <summary>
    /// Runtime UI component for switching agent motion modes and displaying visual state feedback.
    /// Can be hosted on a World-Space or Screen-Space canvas.
    /// </summary>
    public class AgentModeSwitcherUI : MonoBehaviour
    {
        [SerializeField]
        private AgentMotionController _motionController;

        [Header("UI Buttons")]
        [SerializeField] private Button _fixedModeButton;
        [SerializeField] private Button _relativeModeButton;
        [SerializeField] private Button _intelligentModeButton;

        [Header("Status Feedback")]
        [SerializeField] private Text _statusText;

        public AgentMotionController MotionController
        {
            get => _motionController;
            set
            {
                if (_motionController != null)
                {
                    _motionController.OnModeChanged -= HandleModeChanged;
                }
                _motionController = value;
                if (_motionController != null)
                {
                    _motionController.OnModeChanged += HandleModeChanged;
                    UpdateStatusDisplay(_motionController.CurrentMode);
                }
            }
        }

        public Button FixedModeButton
        {
            get => _fixedModeButton;
            set => _fixedModeButton = value;
        }

        public Button RelativeModeButton
        {
            get => _relativeModeButton;
            set => _relativeModeButton = value;
        }

        public Button IntelligentModeButton
        {
            get => _intelligentModeButton;
            set => _intelligentModeButton = value;
        }

        public Text StatusText
        {
            get => _statusText;
            set => _statusText = value;
        }

        public event Action<MotionMode> OnModeSelected;

        public void Awake()
        {
            if (_motionController == null)
            {
                _motionController = FindAnyObjectByType<AgentMotionController>();
            }

            BindButtons();
        }

        public void OnEnable()
        {
            if (_motionController != null)
            {
                _motionController.OnModeChanged -= HandleModeChanged;
                _motionController.OnModeChanged += HandleModeChanged;
                UpdateStatusDisplay(_motionController.CurrentMode);
            }
        }

        public void OnDisable()
        {
            if (_motionController != null)
            {
                _motionController.OnModeChanged -= HandleModeChanged;
            }
        }

        public void BindButtons()
        {
            if (_fixedModeButton != null)
            {
                _fixedModeButton.onClick.RemoveListener(SetFixedMode);
                _fixedModeButton.onClick.AddListener(SetFixedMode);
            }

            if (_relativeModeButton != null)
            {
                _relativeModeButton.onClick.RemoveListener(SetRelativeToUserMode);
                _relativeModeButton.onClick.AddListener(SetRelativeToUserMode);
            }

            if (_intelligentModeButton != null)
            {
                _intelligentModeButton.onClick.RemoveListener(SetIntelligentMode);
                _intelligentModeButton.onClick.AddListener(SetIntelligentMode);
            }
        }

        public void SetFixedMode() => SelectMode(MotionMode.Fixed);
        public void SetRelativeToUserMode() => SelectMode(MotionMode.RelativeToUser);
        public void SetIntelligentMode() => SelectMode(MotionMode.Intelligent);

        public void SelectMode(MotionMode mode)
        {
            if (_motionController != null)
            {
                _motionController.SetMode(mode);
            }
            OnModeSelected?.Invoke(mode);
        }

        private void HandleModeChanged(MotionMode mode)
        {
            UpdateStatusDisplay(mode);
        }

        public void UpdateStatusDisplay(MotionMode mode)
        {
            if (_statusText != null)
            {
                _statusText.text = $"Mode: {mode}";
            }
        }
    }
}
