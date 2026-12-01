using UnityEngine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))]
public class WolfPlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float walkSpeed = 2.1f;
    [SerializeField] private float runSpeed = 4.2f;
    [SerializeField] private float sprintSpeed = 8.5f;
    [SerializeField] private float acceleration = 12f;
    [SerializeField] private float deceleration = 18f;
    [SerializeField] private float turnSpeed = 220f;
    [SerializeField] private float sprintTurnSpeed = 160f;
    [SerializeField] private float gravity = -22f;
    [SerializeField] private float jumpHeight = 1.15f;

    [Header("Animation")]
    [SerializeField] private float animationSmooth = 0.12f;
    [SerializeField] private float walkInputThreshold = 0.35f;

    [Header("Camera")]
    [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 2.8f, -5.8f);
    [SerializeField] private float cameraLookHeight = 1.1f;
    [SerializeField] private float cameraSmooth = 10f;

    private CharacterController characterController;
    private Animator wolfAnimator;
    private Transform followCamera;

    private Vector3 verticalVelocity;
    private Vector3 horizontalVelocity;

    private Vector2 joystickInput;
    private RectTransform joystickBase;
    private RectTransform joystickKnob;

    private bool jumpQueued;
    private bool mobileAttackQueued;
    private bool isDead;
    private bool isSprinting;

    private float currentAnimationSpeed;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        wolfAnimator = GetComponentInChildren<Animator>();
    }

    private void Start()
    {
        ConfigureCharacterController();
        FindAndPlaceCamera();

        if (Application.isMobilePlatform)
            CreateMobileControls();

        if (wolfAnimator != null)
        {
            wolfAnimator.applyRootMotion = false;
            wolfAnimator.SetFloat("MoveSpeed", 0f);
            wolfAnimator.SetBool("Grounded", true);
            wolfAnimator.SetBool("IsSprinting", false);
        }
    }

    private void Update()
    {
        if (wolfAnimator != null && !isDead)
            ReadActionInputs();

        Vector2 input = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")
        );

        if (input.sqrMagnitude < 0.01f)
            input = joystickInput;

        input = Vector2.ClampMagnitude(input, 1f);

        float inputAmount = input.magnitude;

        Vector3 cameraForward = followCamera != null
            ? Vector3.ProjectOnPlane(followCamera.forward, Vector3.up).normalized
            : Vector3.forward;

        Vector3 cameraRight = followCamera != null
            ? Vector3.ProjectOnPlane(followCamera.right, Vector3.up).normalized
            : Vector3.right;

        Vector3 moveDirection =
            cameraForward * input.y +
            cameraRight * input.x;

        if (moveDirection.sqrMagnitude > 1f)
            moveDirection.Normalize();

        bool isMoving = inputAmount > 0.01f && !isDead;

        bool shiftHeld =
            Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift);

        bool mobileFastInput =
            Application.isMobilePlatform && inputAmount > 0.82f;

        isSprinting = isMoving && (shiftHeld || mobileFastInput);

        float targetSpeed = 0f;

        if (isMoving)
        {
            if (isSprinting)
                targetSpeed = sprintSpeed;
            else if (inputAmount < walkInputThreshold)
                targetSpeed = walkSpeed;
            else
                targetSpeed = runSpeed;
        }

        Vector3 desiredVelocity =
            moveDirection * targetSpeed * Mathf.Clamp01(inputAmount);

        float movementRate = isMoving ? acceleration : deceleration;

        horizontalVelocity = Vector3.MoveTowards(
            horizontalVelocity,
            desiredVelocity,
            movementRate * Time.deltaTime
        );

        if (isDead)
            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                Vector3.zero,
                deceleration * Time.deltaTime
            );

        // Smooth turning
        if (moveDirection.sqrMagnitude > 0.01f && !isDead)
        {
            float activeTurnSpeed = isSprinting
                ? sprintTurnSpeed
                : turnSpeed;

            Quaternion targetRotation =
                Quaternion.LookRotation(moveDirection, Vector3.up);

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                activeTurnSpeed * Time.deltaTime
            );
        }

        // Gravity and jumping
        bool grounded = characterController.isGrounded;

        bool jumpPressed =
            Input.GetKeyDown(KeyCode.Space) || jumpQueued;

        jumpQueued = false;

        if (jumpPressed && grounded && !isDead)
        {
            verticalVelocity.y =
                Mathf.Sqrt(jumpHeight * -2f * gravity);

            grounded = false;
        }
        else if (grounded && verticalVelocity.y < 0f)
        {
            verticalVelocity.y = -2f;
        }
        else
        {
            verticalVelocity.y += gravity * Time.deltaTime;
        }

        Vector3 frameVelocity =
            horizontalVelocity + Vector3.up * verticalVelocity.y;

        characterController.Move(frameVelocity * Time.deltaTime);

        UpdateAnimator();
    }

    private void UpdateAnimator()
    {
        if (wolfAnimator == null)
            return;

        float actualSpeed = horizontalVelocity.magnitude;

        // Animator hızını hareket hızına göre yumuşakça güncelle
        float animationTarget = actualSpeed;

        currentAnimationSpeed = Mathf.Lerp(
            currentAnimationSpeed,
            animationTarget,
            1f - Mathf.Exp(-10f * Time.deltaTime)
        );

        wolfAnimator.SetFloat(
            "MoveSpeed",
            currentAnimationSpeed,
            animationSmooth,
            Time.deltaTime
        );

        wolfAnimator.SetBool(
            "Grounded",
            characterController.isGrounded
        );

        wolfAnimator.SetBool(
            "IsSprinting",
            isSprinting
        );

        // Sprint blend parametresi varsa kullanılır.
        // Animator'da SprintBlend Float olarak bulunmalıdır.
        if (HasParameter("SprintBlend"))
        {
            float sprintTarget = isSprinting ? 1f : 0f;

            float currentSprintBlend =
                wolfAnimator.GetFloat("SprintBlend");

            wolfAnimator.SetFloat(
                "SprintBlend",
                Mathf.Lerp(
                    currentSprintBlend,
                    sprintTarget,
                    Time.deltaTime * 6f
                )
            );
        }
    }

    private bool HasParameter(string parameterName)
    {
        foreach (AnimatorControllerParameter parameter in wolfAnimator.parameters)
        {
            if (parameter.name == parameterName)
                return true;
        }

        return false;
    }

    private void ReadActionInputs()
    {
        if (Input.GetKeyDown(KeyCode.F) ||
            Input.GetKeyDown(KeyCode.Alpha1) ||
            Input.GetMouseButtonDown(0) ||
            mobileAttackQueued)
        {
            if (HasParameter("Attack1"))
                wolfAnimator.SetTrigger("Attack1");

            mobileAttackQueued = false;
        }

        if (Input.GetKeyDown(KeyCode.G) ||
            Input.GetKeyDown(KeyCode.Alpha2))
        {
            if (HasParameter("Attack2"))
                wolfAnimator.SetTrigger("Attack2");
        }

        if (Input.GetKeyDown(KeyCode.H) ||
            Input.GetKeyDown(KeyCode.Alpha3))
        {
            if (HasParameter("Attack3"))
                wolfAnimator.SetTrigger("Attack3");
        }

        if (Input.GetKeyDown(KeyCode.B) && HasParameter("Hit"))
            wolfAnimator.SetTrigger("Hit");

        if (Input.GetKeyDown(KeyCode.K))
        {
            if (HasParameter("Die"))
                wolfAnimator.SetTrigger("Die");

            isDead = true;
            isSprinting = false;
            horizontalVelocity = Vector3.zero;
        }
    }

    private void LateUpdate()
    {
        if (followCamera == null)
            return;

        Vector3 targetPosition =
            transform.position + transform.rotation * cameraOffset;

        float blend =
            1f - Mathf.Exp(-cameraSmooth * Time.deltaTime);

        followCamera.position = Vector3.Lerp(
            followCamera.position,
            targetPosition,
            blend
        );

        Vector3 lookTarget =
            transform.position + Vector3.up * cameraLookHeight;

        Quaternion lookRotation = Quaternion.LookRotation(
            lookTarget - followCamera.position,
            Vector3.up
        );

        followCamera.rotation = Quaternion.Slerp(
            followCamera.rotation,
            lookRotation,
            blend
        );
    }

    private void ConfigureCharacterController()
    {
        characterController.height = 3.4f;
        characterController.radius = 0.72f;
        characterController.center = new Vector3(0f, 1.7f, 0f);
        characterController.slopeLimit = 45f;
        characterController.stepOffset = 0.3f;
        characterController.skinWidth = 0.08f;
    }

    private void FindAndPlaceCamera()
    {
        Camera mainCamera = Camera.main;

        if (mainCamera == null)
            return;

        followCamera = mainCamera.transform;

        followCamera.position =
            transform.position + transform.rotation * cameraOffset;

        Vector3 lookTarget =
            transform.position + Vector3.up * cameraLookHeight;

        followCamera.rotation = Quaternion.LookRotation(
            lookTarget - followCamera.position,
            Vector3.up
        );
    }

    private void CreateMobileControls()
    {
        EventSystem eventSystem = FindObjectOfType<EventSystem>();

        if (eventSystem == null)
        {
            GameObject eventSystemObject =
                new GameObject("Mobile Input EventSystem");

            eventSystemObject.AddComponent<EventSystem>();
            eventSystemObject.AddComponent<StandaloneInputModule>();
        }

        GameObject canvasObject =
            new GameObject("Mobile Controls Canvas");

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler =
            canvasObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920f, 1080f);

        scaler.matchWidthOrHeight = 0.5f;

        canvasObject.AddComponent<GraphicRaycaster>();

        CreateJoystick(canvasObject.transform);

        CreateTouchButton(
            canvasObject.transform,
            "ZIPLA",
            new Vector2(145f, 145f),
            JumpButtonPressed
        );

        CreateTouchButton(
            canvasObject.transform,
            "SALDIR",
            new Vector2(315f, 125f),
            AttackButtonPressed
        );
    }

    private void CreateJoystick(Transform canvasTransform)
    {
        GameObject baseObject =
            new GameObject("Hareket Joystick");

        baseObject.transform.SetParent(canvasTransform, false);

        Image baseImage = baseObject.AddComponent<Image>();

        baseImage.sprite =
            Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");

        baseImage.color =
            new Color(0.08f, 0.1f, 0.12f, 0.42f);

        joystickBase = baseObject.GetComponent<RectTransform>();

        joystickBase.anchorMin = Vector2.zero;
        joystickBase.anchorMax = Vector2.zero;
        joystickBase.pivot = new Vector2(0.5f, 0.5f);
        joystickBase.anchoredPosition = new Vector2(145f, 145f);
        joystickBase.sizeDelta = new Vector2(170f, 170f);

        GameObject knobObject =
            new GameObject("Joystick Dugmesi");

        knobObject.transform.SetParent(baseObject.transform, false);

        Image knobImage = knobObject.AddComponent<Image>();

        knobImage.sprite = baseImage.sprite;
        knobImage.color =
            new Color(0.78f, 0.84f, 0.9f, 0.72f);

        joystickKnob = knobObject.GetComponent<RectTransform>();

        joystickKnob.anchorMin = new Vector2(0.5f, 0.5f);
        joystickKnob.anchorMax = new Vector2(0.5f, 0.5f);
        joystickKnob.pivot = new Vector2(0.5f, 0.5f);
        joystickKnob.sizeDelta = new Vector2(72f, 72f);
        joystickKnob.anchoredPosition = Vector2.zero;

        EventTrigger trigger =
            baseObject.AddComponent<EventTrigger>();

        AddTouchEvent(
            trigger,
            EventTriggerType.PointerDown,
            JoystickDragged
        );

        AddTouchEvent(
            trigger,
            EventTriggerType.Drag,
            JoystickDragged
        );

        AddTouchEvent(
            trigger,
            EventTriggerType.PointerUp,
            JoystickReleased
        );
    }

    private void CreateTouchButton(
        Transform canvasTransform,
        string label,
        Vector2 offset,
        System.Action callback)
    {
        GameObject buttonObject =
            new GameObject(label + " Button");

        buttonObject.transform.SetParent(canvasTransform, false);

        Image image = buttonObject.AddComponent<Image>();

        image.sprite =
            Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");

        image.color =
            new Color(0.12f, 0.15f, 0.18f, 0.62f);

        RectTransform rect =
            buttonObject.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(1f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.anchoredPosition =
            new Vector2(-offset.x, offset.y);

        rect.sizeDelta = new Vector2(142f, 142f);

        GameObject textObject = new GameObject("Label");

        textObject.transform.SetParent(buttonObject.transform, false);

        Text text = textObject.AddComponent<Text>();

        text.font =
            Resources.GetBuiltinResource<Font>("Arial.ttf");

        text.text = label;
        text.fontSize = 24;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;

        RectTransform textRect =
            textObject.GetComponent<RectTransform>();

        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        EventTrigger trigger =
            buttonObject.AddComponent<EventTrigger>();

        EventTrigger.Entry entry =
            new EventTrigger.Entry();

        entry.eventID = EventTriggerType.PointerDown;

        entry.callback.AddListener(
            delegate (BaseEventData data)
            {
                callback();
            }
        );

        trigger.triggers.Add(entry);
    }

    private void AddTouchEvent(
        EventTrigger trigger,
        EventTriggerType eventType,
        System.Action<PointerEventData> callback)
    {
        EventTrigger.Entry entry =
            new EventTrigger.Entry();

        entry.eventID = eventType;

        entry.callback.AddListener(
            delegate (BaseEventData data)
            {
                callback((PointerEventData)data);
            }
        );

        trigger.triggers.Add(entry);
    }

    private void JoystickDragged(PointerEventData eventData)
    {
        Vector2 localPoint;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            joystickBase,
            eventData.position,
            eventData.pressEventCamera,
            out localPoint))
        {
            return;
        }

        Vector2 clamped =
            Vector2.ClampMagnitude(localPoint, 65f);

        joystickInput = clamped / 65f;

        if (joystickKnob != null)
            joystickKnob.anchoredPosition = clamped;
    }

    private void JoystickReleased(PointerEventData eventData)
    {
        joystickInput = Vector2.zero;

        if (joystickKnob != null)
            joystickKnob.anchoredPosition = Vector2.zero;
    }

    private void JumpButtonPressed()
    {
        jumpQueued = true;
    }

    private void AttackButtonPressed()
    {
        mobileAttackQueued = true;
    }
}
