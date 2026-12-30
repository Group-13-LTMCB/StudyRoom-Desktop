using System;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class LogoutHudController : MonoBehaviour
{
    private UIDocument _uiDocument;
    private Button _usernameEditButton;
    private Label _usernameLabel;
    private VisualElement _usernameEditIcon;

    private VisualElement _renameModal;
    private Button _closeRenameModalButton;
    private VisualElement _closeRenameModalIcon;
    private TextField _renameInput;
    private Label _renamePlaceholder;
    private Label _renameStatusLabel;
    private Button _cancelRenameButton;
    private Button _confirmRenameButton;

    private ClickToMoveController _playerController;
    private bool _lockedPlayerInput;
    private bool _isSaving;
    private Func<bool> _previousEscInterceptor;

    public bool IsRenameModalOpen => _renameModal != null && !_renameModal.ClassListContains("hidden");

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        StudentDisplayNameService.OnDisplayNameChanged -= HandleDisplayNameChanged;
        StudentDisplayNameService.OnDisplayNameChanged += HandleDisplayNameChanged;
        BindUI();
        RefreshStudentProfile();
    }

    private void Start()
    {
        BindUI();
        RefreshStudentProfile();
        StudentDisplayNameService.EnsureServerSyncStarted();
    }

    private void OnDisable()
    {
        StudentDisplayNameService.OnDisplayNameChanged -= HandleDisplayNameChanged;
        CloseRenameModalImmediate();
        UnbindUI();
    }

    private void OnDestroy()
    {
        StudentDisplayNameService.OnDisplayNameChanged -= HandleDisplayNameChanged;
        ReleasePlayerInputLock();
        RestoreEscapeInterceptor();
    }

    public void RefreshStudentProfile()
    {
        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _usernameLabel ??= root.Q<Label>("ProfileUsernameLabel");
        if (_usernameLabel != null)
            _usernameLabel.text = StudentDisplayNameService.ResolveCurrentDisplayName("Sinh viên");
    }

    private void HandleDisplayNameChanged(string _)
    {
        RefreshStudentProfile();
    }

    private void BindUI()
    {
        UnbindUI();

        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _usernameEditButton = root.Q<Button>("UsernameEditButton");
        _usernameLabel = root.Q<Label>("ProfileUsernameLabel");
        _usernameEditIcon = root.Q<VisualElement>("UsernameEditIcon");

        _renameModal = root.Q<VisualElement>("RenameProfileModal");
        _closeRenameModalButton = root.Q<Button>("CloseRenameModalButton");
        _closeRenameModalIcon = root.Q<VisualElement>("CloseRenameModalIcon");
        _renameInput = root.Q<TextField>("RenameDisplayNameInput");
        _renamePlaceholder = root.Q<Label>("RenameInputPlaceholder");
        _renameStatusLabel = root.Q<Label>("RenameStatusLabel");
        _cancelRenameButton = root.Q<Button>("CancelRenameButton");
        _confirmRenameButton = root.Q<Button>("ConfirmRenameButton");

        CozyIconBinder.Bind(_usernameEditIcon, CozyIconType.EditPencil, new Color(1f, 0.976f, 0.949f, 0.92f));
        CozyIconBinder.Bind(_closeRenameModalIcon, CozyIconType.Close, new Color(0.243f, 0.153f, 0.137f, 1f));

        if (_usernameEditButton != null)
            _usernameEditButton.clicked += OpenRenameModal;

        if (_closeRenameModalButton != null)
            _closeRenameModalButton.clicked += HandleCancelRenameClicked;

        if (_cancelRenameButton != null)
            _cancelRenameButton.clicked += HandleCancelRenameClicked;

        if (_confirmRenameButton != null)
            _confirmRenameButton.clicked += HandleConfirmRenameClicked;

        if (_renameModal != null)
            _renameModal.RegisterCallback<ClickEvent>(HandleRenameBackdropClicked);

        if (_renameInput != null)
        {
            _renameInput.RegisterValueChangedCallback(HandleRenameInputChanged);
            _renameInput.RegisterCallback<KeyDownEvent>(HandleRenameInputKeyDown, TrickleDown.TrickleDown);
            UpdateRenamePlaceholder(_renameInput.value);
        }
    }

    private void UnbindUI()
    {
        if (_usernameEditButton != null)
            _usernameEditButton.clicked -= OpenRenameModal;

        if (_closeRenameModalButton != null)
            _closeRenameModalButton.clicked -= HandleCancelRenameClicked;

        if (_cancelRenameButton != null)
            _cancelRenameButton.clicked -= HandleCancelRenameClicked;

        if (_confirmRenameButton != null)
            _confirmRenameButton.clicked -= HandleConfirmRenameClicked;

        if (_renameModal != null)
            _renameModal.UnregisterCallback<ClickEvent>(HandleRenameBackdropClicked);

        if (_renameInput != null)
        {
            _renameInput.UnregisterValueChangedCallback(HandleRenameInputChanged);
            _renameInput.UnregisterCallback<KeyDownEvent>(HandleRenameInputKeyDown, TrickleDown.TrickleDown);
        }
    }

    public void OpenRenameModal()
    {
        if (_renameModal == null || _isSaving)
            return;

        CozyUiAudio.PlayClick();
        AudioManager.Instance?.PlayPopupOpenSfx();

        HideRenameError();

        string currentName = StudentDisplayNameService.ResolveCurrentDisplayName(string.Empty);
        string initialValue = StudentDisplayNameService.IsDefaultPlaceholderName(currentName)
            ? string.Empty
            : currentName;

        if (_renameInput != null)
        {
            _renameInput.SetValueWithoutNotify(initialValue);
            UpdateRenamePlaceholder(initialValue);
        }

        SetRenameBusy(false);
        _renameModal.RemoveFromClassList("hidden");
        AcquirePlayerInputLock();
        RegisterEscapeInterceptor();

        _renameInput?.schedule.Execute(() =>
        {
            if (IsRenameModalOpen)
                _renameInput.Focus();
        }).StartingIn(20);
    }

    private void HandleCancelRenameClicked()
    {
        if (_isSaving) return;
        CozyUiAudio.PlayClick();
        CloseRenameModalImmediate();
    }

    private void HandleRenameBackdropClicked(ClickEvent evt)
    {
        if (_isSaving) return;
        if (evt.target == _renameModal)
            CloseRenameModalImmediate();
    }

    private void HandleRenameInputChanged(ChangeEvent<string> evt)
    {
        UpdateRenamePlaceholder(evt.newValue);
        HideRenameError();
    }

    private void HandleRenameInputKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
        {
            evt.StopPropagation();
            HandleConfirmRenameClicked();
        }
        else if (evt.keyCode == KeyCode.Escape)
        {
            evt.StopPropagation();
            if (!_isSaving)
                CloseRenameModalImmediate();
        }
    }

    private async void HandleConfirmRenameClicked()
    {
        if (_isSaving) return;

        CozyUiAudio.PlayClick();
        string rawInput = _renameInput != null ? _renameInput.value : string.Empty;

        if (!StudentDisplayNameService.TryValidateDisplayName(rawInput, out string normalized, out string validationError))
        {
            ShowRenameError(validationError);
            return;
        }

        SetRenameBusy(true);
        HideRenameError();

        try
        {
            var result = await StudentDisplayNameService.UpdateDisplayNameAsync(normalized);
            if (this == null) return;

            SetRenameBusy(false);
            if (!result.Success)
            {
                ShowRenameError(result.ErrorMessage);
                return;
            }

            RefreshStudentProfile();
            CloseRenameModalImmediate();
        }
        catch (Exception ex)
        {
            if (this == null) return;
            SetRenameBusy(false);
            ShowRenameError($"Không thể lưu tên: {ex.Message}");
        }
    }

    private void CloseRenameModalImmediate()
    {
        _renameInput?.Blur();
        _renameModal?.AddToClassList("hidden");
        HideRenameError();
        ReleasePlayerInputLock();
        RestoreEscapeInterceptor();
    }

    private void SetRenameBusy(bool busy)
    {
        _isSaving = busy;
        if (_confirmRenameButton != null)
        {
            _confirmRenameButton.SetEnabled(!busy);
            _confirmRenameButton.text = busy ? "Đang lưu..." : "Lưu tên";
        }
        if (_cancelRenameButton != null)
            _cancelRenameButton.SetEnabled(!busy);
        if (_closeRenameModalButton != null)
            _closeRenameModalButton.SetEnabled(!busy);
    }

    private void UpdateRenamePlaceholder(string currentValue)
    {
        if (_renamePlaceholder == null) return;
        if (string.IsNullOrEmpty(currentValue))
            _renamePlaceholder.RemoveFromClassList("hidden");
        else
            _renamePlaceholder.AddToClassList("hidden");
    }

    private void ShowRenameError(string message)
    {
        if (_renameStatusLabel == null) return;
        _renameStatusLabel.text = message;
        _renameStatusLabel.RemoveFromClassList("hidden");
    }

    private void HideRenameError()
    {
        _renameStatusLabel?.AddToClassList("hidden");
    }

    private void AcquirePlayerInputLock()
    {
        if (_lockedPlayerInput) return;
        if (_playerController == null)
            _playerController = FindFirstObjectByType<ClickToMoveController>();
        if (_playerController != null)
        {
            _playerController.SetInputLocked(this, true);
            _lockedPlayerInput = true;
        }
    }

    private void ReleasePlayerInputLock()
    {
        if (!_lockedPlayerInput) return;
        _lockedPlayerInput = false;
        if (_playerController != null)
            _playerController.SetInputLocked(this, false);
    }

    private void RegisterEscapeInterceptor()
    {
        if (SystemMenuController.ExternalEscapeInterceptor == (Func<bool>)HandleEscapeKey)
            return;
        _previousEscInterceptor = SystemMenuController.ExternalEscapeInterceptor;
        SystemMenuController.ExternalEscapeInterceptor = HandleEscapeKey;
    }

    private void RestoreEscapeInterceptor()
    {
        if (SystemMenuController.ExternalEscapeInterceptor == (Func<bool>)HandleEscapeKey)
            SystemMenuController.ExternalEscapeInterceptor = _previousEscInterceptor;
        _previousEscInterceptor = null;
    }

    private bool HandleEscapeKey()
    {
        if (IsRenameModalOpen)
        {
            if (!_isSaving)
                CloseRenameModalImmediate();
            return true;
        }
        return _previousEscInterceptor != null && _previousEscInterceptor.Invoke();
    }
}
