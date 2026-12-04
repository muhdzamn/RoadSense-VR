using System.Collections;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Runtime scenario flow for latestscene. It creates its own small uGUI hierarchy so the
/// existing road, Porsche and driving mechanics remain untouched.
/// </summary>
public sealed class ScenarioSelectionSystem : MonoBehaviour
{
    public enum ScenarioState { ScenarioSelection, FreePlay, ReverseParking, EmergencyBraking, PedestrianCrossing, Settings }
    public ScenarioState State { get; private set; } = ScenarioState.ScenarioSelection;

    static readonly Color Navy = new Color32(17, 28, 49, 255);
    static readonly Color NavyLight = new Color32(28, 45, 73, 255);
    static readonly Color Blue = new Color32(52, 133, 235, 255);
    static readonly Color BlueHover = new Color32(73, 153, 250, 255);
    static readonly Color White = new Color32(245, 248, 252, 255);
    static readonly Color Muted = new Color32(163, 177, 197, 255);
    static readonly Color Disabled = new Color32(79, 91, 109, 255);

    Canvas canvas;
    GameObject selectionPanel;
    GameObject settingsPanel;
    Button settingsButton;
    BeginnerPorsche vehicle;
    float timeScaleBeforeMenu = 1f;
    bool initialized;
    ScenarioState stateBeforeSettings = ScenarioState.FreePlay;
    bool vehicleEnabledBeforeSettings;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var sceneName = SceneManager.GetActiveScene().name;
        if (!string.Equals(sceneName, "latestscene", System.StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(sceneName, "driving", System.StringComparison.OrdinalIgnoreCase)) return;
        if (FindFirstObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include) != null) return;
        new GameObject("Scenario Selection System").AddComponent<ScenarioSelectionSystem>();
    }

    IEnumerator Start()
    {
        yield return null;
        if (initialized) yield break;
        initialized = true;
        RoadSense.Hardware.WheelInput.ResetHandledExternally = true; // wheel reset -> HandleWheelButtons()
        vehicle = FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        timeScaleBeforeMenu = Time.timeScale;
        BuildInterface();
        EnterScenarioSelection();
        yield return null;      // NEW: let the scenario objects finish their own Start
        LaunchFromUrl();        // NEW: start the scenario chosen on the website, if any
    }

    // NEW: reads ?scenario=... from the page URL (see LaunchParams.cs)
    void LaunchFromUrl()
    {
        switch (LaunchParams.Scenario)
        {
            case "reverse":    StartReverseParking();     break;
            case "emergency":  StartEmergencyBraking();   break;
            case "pedestrian": StartPedestrianCrossing(); break;
            case "free":       StartFreePlay();           break;
        }
    }

    void BuildInterface()
    {
        EnsureEventSystem();
        var canvasObject = new GameObject("Scenario UI Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = .5f;

        selectionPanel = CreateFullscreenPanel("Scenario Selection Menu", new Color(0.035f, .055f, .09f, .90f));
        var card = CreateCard(selectionPanel.transform, "Scenario Card", new Vector2(620, 800));
        var content = card.transform;
        var menuLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        menuLayout.spacing = 14;
        menuLayout.padding = new RectOffset(46, 46, 34, 34);
        menuLayout.childAlignment = TextAnchor.MiddleCenter;
        menuLayout.childControlWidth = true;
        menuLayout.childControlHeight = true;
        menuLayout.childForceExpandWidth = false;
        menuLayout.childForceExpandHeight = false;

        var title = CreateText(content, "SELECT SCENARIO", 38, White, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(520, 70), FontStyle.Bold);
        var titleLayout = title.gameObject.AddComponent<LayoutElement>();
        titleLayout.preferredWidth = 520;
        titleLayout.preferredHeight = 70;

        var subtitle = CreateText(content, "Choose how you want to drive", 20, Muted, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(520, 42), FontStyle.Normal);
        var subtitleLayout = subtitle.gameObject.AddComponent<LayoutElement>();
        subtitleLayout.preferredWidth = 520;
        subtitleLayout.preferredHeight = 42;

        var reverse = CreateScenarioButton(content, "Reverse Parking", true);
        AddButtonLayout(reverse); reverse.onClick.AddListener(StartReverseParking);
        
        var emergency = CreateScenarioButton(content, "Emergency Braking", true);
        AddButtonLayout(emergency);

        emergency.onClick.AddListener(() =>
        {
            Debug.Log("EMERGENCY BUTTON CLICK RECEIVED!");
            StartEmergencyBraking();
        });

        var pedestrian = CreateScenarioButton(content, "Pedestrian Crossing", true);
        AddButtonLayout(pedestrian); pedestrian.onClick.AddListener(StartPedestrianCrossing);
        var freePlayButton = CreateScenarioButton(content, "Free Play", true);
        AddButtonLayout(freePlayButton);
        freePlayButton.onClick.AddListener(StartFreePlay);
        // Steering wheel calibration screen (WheelCalibrationUI) can be opened from the menu.
        var wheelButton = CreateButton(content, "Steering Wheel Setup", NavyLight, BlueHover, new Vector2(500, 78));
        AddButtonLayout(wheelButton); wheelButton.onClick.AddListener(OpenWheelCalibration);

        var hint = CreateText(content, "Select a driving test or free drive", 17, Muted, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(520, 35), FontStyle.Normal);
        var hintLayout = hint.gameObject.AddComponent<LayoutElement>();
        hintLayout.preferredWidth = 520;
        hintLayout.preferredHeight = 35;

        settingsButton = CreateButton(canvas.transform, "Settings", Blue, BlueHover, new Vector2(178, 58));
        var settingsRect = settingsButton.GetComponent<RectTransform>();
        settingsRect.anchorMin = Vector2.one;
        settingsRect.anchorMax = Vector2.one;
        settingsRect.pivot = Vector2.one;
        settingsRect.anchoredPosition = new Vector2(-34, -34);
        settingsButton.onClick.AddListener(OpenSettings);
        settingsButton.gameObject.SetActive(false);

        settingsPanel = CreateFullscreenPanel("Settings Panel", new Color(0.035f, .055f, .09f, .90f));
        var settingsCard = CreateCard(settingsPanel.transform, "Settings Card", new Vector2(570, 440));
        var settingsContent = settingsCard.transform;
        CreateText(settingsContent, "SETTINGS", 36, White, TextAnchor.MiddleCenter, new Vector2(0, -82), new Vector2(500, 64), FontStyle.Bold);
        CreateText(settingsContent, "Current driving session paused", 18, Muted, TextAnchor.MiddleCenter, new Vector2(0, -136), new Vector2(500, 36), FontStyle.Normal);
        var resume = CreateButton(settingsContent, "Resume", Blue, BlueHover, new Vector2(430, 64));
        resume.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 4);
        resume.onClick.AddListener(ResumeFreePlay);
        var exit = CreateButton(settingsContent, "Change Scenario", NavyLight, BlueHover, new Vector2(430, 64));
        exit.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 88);
        exit.onClick.AddListener(ExitToScenarioSelection);
        var wheelSetup = CreateButton(settingsContent, "Steering Wheel Setup", NavyLight, BlueHover, new Vector2(430, 64));
        wheelSetup.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 172);
        wheelSetup.onClick.AddListener(OpenWheelCalibration);
        settingsPanel.SetActive(false);
    }

    void EnsureEventSystem()
    {
        var eventSystem = FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (eventSystem == null)
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        else if (eventSystem.GetComponent<BaseInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    GameObject CreateFullscreenPanel(string name, Color color)
    {
        var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas.transform, false);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = color;
        return panel;
    }

    GameObject CreateCard(Transform parent, string name, Vector2 size)
    {
        var card = new GameObject(name, typeof(RectTransform), typeof(Image));
        card.transform.SetParent(parent, false);
        var rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(.5f, .5f);
        rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        card.GetComponent<Image>().color = Navy;
        return card;
    }

    Button CreateScenarioButton(Transform parent, string label, bool interactable)
    {
        var button = CreateButton(parent, label, interactable ? Blue : Disabled, BlueHover, new Vector2(500, 78));
        button.interactable = interactable;
        return button;
    }

    void AddButtonLayout(Button button)
    {
        var layout = button.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = 500;
        layout.preferredHeight = 78;
        layout.minWidth = 500;
        layout.minHeight = 78;
    }

    Button CreateButton(Transform parent, string label, Color normal, Color highlighted, Vector2 size)
    {
        var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        go.GetComponent<RectTransform>().sizeDelta = size;
        var image = go.GetComponent<Image>();
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = normal;
        colors.highlightedColor = highlighted;
        colors.pressedColor = new Color(highlighted.r * .82f, highlighted.g * .82f, highlighted.b * .82f, 1f);
        colors.selectedColor = highlighted;
        colors.disabledColor = new Color(.24f, .28f, .34f, 1f);
        colors.fadeDuration = .08f;
        button.colors = colors;
        go.GetComponent<Image>().color = normal;
        var text = CreateText(go.transform, label, 24, White, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, FontStyle.Bold);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(20, 0);
        text.rectTransform.offsetMax = new Vector2(-20, 0);
        return button;
    }

    Text CreateText(Transform parent, string value, int size, Color color, TextAnchor alignment, Vector2 position, Vector2 dimensions, FontStyle style)
    {
        var go = new GameObject(value + " Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(.5f, .5f);
        rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
        var text = go.GetComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    void EnterScenarioSelection()
    {
        var emergencyScenario = FindFirstObjectByType<RoadSense.Scenarios.EmergencyBrakingScenario>(FindObjectsInactive.Include);
        if (emergencyScenario != null) emergencyScenario.DisarmScenario();
        var pedestrianScenario = FindFirstObjectByType<RoadSense.Scenarios.PedestrianCrossingScenario>(FindObjectsInactive.Include);
        if (pedestrianScenario != null) pedestrianScenario.DisarmScenario();
        var reverse = FindFirstObjectByType<RoadSense.Scenarios.ReverseParkingScenario>(FindObjectsInactive.Include); if(reverse)reverse.DisarmScenario();
        var referenceCrossing=FindAnyObjectByType<RoadSense.Scenarios.ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include);if(referenceCrossing)referenceCrossing.DisarmScenario();
        State = ScenarioState.ScenarioSelection;
        Time.timeScale = 0f;
        if (vehicle != null) vehicle.enabled = false;
        if (selectionPanel != null) selectionPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (settingsButton != null) settingsButton.gameObject.SetActive(false);
    }

    void StartReverseParking()
    {
        var scenario=FindFirstObjectByType<RoadSense.Scenarios.ReverseParkingScenario>(FindObjectsInactive.Include);if(!scenario)return;
        State=ScenarioState.ReverseParking;Time.timeScale=1f;
        if(vehicle){vehicle.enabled=true;if(vehicle.followCamera)vehicle.followCamera.enabled=true;vehicle.ResetCameraToFirstPerson();}
        scenario.gameObject.SetActive(true);scenario.StartScenario();selectionPanel.SetActive(false);settingsPanel.SetActive(false);settingsButton.gameObject.SetActive(true);EventSystem.current?.SetSelectedGameObject(null);
    }

    void StartFreePlay()
    {
        State = ScenarioState.FreePlay;
        Time.timeScale = 1f;
        if (vehicle != null)
        {
            vehicle.enabled = true;
            if (vehicle.followCamera != null) vehicle.followCamera.enabled = true;
            vehicle.ResetCameraToFirstPerson();
        }
        selectionPanel.SetActive(false);
        settingsPanel.SetActive(false);
        settingsButton.gameObject.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(null);
    }

    void StartEmergencyBraking()
{
    Debug.Log("Emergency Braking button clicked!");

    var scenario = FindAnyObjectByType<
        RoadSense.Scenarios.EmergencyBrakingScenario>(
        FindObjectsInactive.Include);

    if (scenario == null)
    {
        Debug.LogError("EmergencyBrakingScenario NOT FOUND!");
        return;
    }

    Debug.Log("Emergency Braking scenario FOUND!");

    var reverse = FindAnyObjectByType<
        RoadSense.Scenarios.ReverseParkingScenario>(
        FindObjectsInactive.Include);

    if (reverse) reverse.DisarmScenario();

    State = ScenarioState.EmergencyBraking;
    Time.timeScale = 1f;

    scenario.gameObject.SetActive(true);
    scenario.StartScenario();

    if (vehicle)
    {
        vehicle.enabled = true;
        if (vehicle.followCamera)
            vehicle.followCamera.enabled = true;

        vehicle.ResetCameraToFirstPerson();
    }

    selectionPanel.SetActive(false);
    settingsPanel.SetActive(false);
    settingsButton.gameObject.SetActive(true);

    EventSystem.current?.SetSelectedGameObject(null);
}


    void StartPedestrianCrossing()
    {
        var scenario=FindAnyObjectByType<RoadSense.Scenarios.ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include);if(!scenario)return;
        var reverse=FindAnyObjectByType<RoadSense.Scenarios.ReverseParkingScenario>(FindObjectsInactive.Include);if(reverse)reverse.DisarmScenario();
        var emergency=FindAnyObjectByType<RoadSense.Scenarios.EmergencyBrakingScenario>(FindObjectsInactive.Include);if(emergency)emergency.DisarmScenario();
        State=ScenarioState.PedestrianCrossing;Time.timeScale=1f;scenario.ArmScenario();
        if(vehicle){vehicle.enabled=true;if(vehicle.followCamera)vehicle.followCamera.enabled=true;vehicle.ResetCameraToFirstPerson();}
        selectionPanel.SetActive(false);settingsPanel.SetActive(false);settingsButton.gameObject.SetActive(true);EventSystem.current?.SetSelectedGameObject(null);
    }

    void OpenSettings()
    {
        if (State != ScenarioState.FreePlay && State != ScenarioState.ReverseParking && State != ScenarioState.EmergencyBraking && State != ScenarioState.PedestrianCrossing) return;
        stateBeforeSettings = State;
        vehicleEnabledBeforeSettings = vehicle != null && vehicle.enabled;
        if (vehicle != null) vehicle.enabled = false;
        State = ScenarioState.Settings;
        Time.timeScale = 0f;
        settingsPanel.SetActive(true);
        settingsButton.gameObject.SetActive(false);
    }

    void ResumeFreePlay()
    {
        if (State != ScenarioState.Settings) return;
        State = stateBeforeSettings;
        Time.timeScale = 1f;
        if (vehicle != null) vehicle.enabled = vehicleEnabledBeforeSettings;
        settingsPanel.SetActive(false);
        settingsButton.gameObject.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(null);
    }

    void ExitToScenarioSelection()
    {
        Time.timeScale = 1f;
        if (vehicle != null) vehicle.enabled = false;
        EnterScenarioSelection();
    }
    public void ReturnToScenarioSelection() => EnterScenarioSelection();

   
void Update()
{
    // Temporary mouse input diagnostic
    if (UnityEngine.InputSystem.Mouse.current != null &&
        UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
    {
        Debug.Log("MOUSE INPUT RECEIVED BY GAME!");
    }

    if (!initialized ||
        (State != ScenarioState.FreePlay &&
         State != ScenarioState.ReverseParking &&
         State != ScenarioState.EmergencyBraking &&
         State != ScenarioState.PedestrianCrossing))
        return;

    var keyboard = UnityEngine.InputSystem.Keyboard.current;

    if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
    {
        OpenSettings();
    }
}

    // ---------- Steering wheel (RoadSense.Hardware.WheelInput) ----------
    // Only the INPUT source is added here: each scenario's own public reset method is called,
    // exactly what its keyboard reset key (T / R) already does. Scenario logic is unchanged.
    void HandleWheelButtons()
    {
        var wheel = RoadSense.Hardware.WheelInput.Current;
        if (!initialized || wheel == null) return;

        // "Back": while driving -> pause menu, in the pause menu -> resume.
        if (wheel.MenuBackPressed)
        {
            if (State == ScenarioState.Settings) ResumeFreePlay();
            else OpenSettings(); // ignores the request when not driving
        }

        if (!wheel.ResetPressed) return;
        switch (State)
        {
            case ScenarioState.FreePlay:
                if (vehicle) vehicle.ResetVehicle();
                break;
            case ScenarioState.ReverseParking:
                var reverse = FindAnyObjectByType<RoadSense.Scenarios.ReverseParkingScenario>(FindObjectsInactive.Include);
                if (reverse) reverse.ResetScenario();
                break;
            case ScenarioState.EmergencyBraking:
                var emergency = FindAnyObjectByType<RoadSense.Scenarios.EmergencyBrakingScenario>(FindObjectsInactive.Include);
                // same rule as its T key: no reset while it is still waiting to start
                if (emergency && emergency.CurrentPhase != RoadSense.Scenarios.EmergencyBrakingScenario.Phase.Waiting) emergency.ResetScenario();
                break;
            case ScenarioState.PedestrianCrossing:
                var crossing = FindAnyObjectByType<RoadSense.Scenarios.ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include);
                // same rule as its T key
                if (crossing && crossing.CurrentPhase != RoadSense.Scenarios.ReferencePedestrianCrossingScenario.Phase.Ready
                             && crossing.CurrentPhase != RoadSense.Scenarios.ReferencePedestrianCrossingScenario.Phase.WaitingForApproach)
                    crossing.ResetScenario();
                break;
        }
    }

    void LateUpdate() => HandleWheelButtons();

    void OpenWheelCalibration()
    {
        var wheel = RoadSense.Hardware.WheelInput.GetOrCreate();
        var screen = wheel.GetComponent<RoadSense.Hardware.WheelCalibrationUI>();
        if (screen) screen.SetOpen(true);
    }


    void OnDestroy()
    {
        RoadSense.Hardware.WheelInput.ResetHandledExternally = false;
        if (Time.timeScale == 0f) Time.timeScale = timeScaleBeforeMenu;
    }
}