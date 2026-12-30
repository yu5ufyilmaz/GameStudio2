using System.Collections;
using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.UI;
using UnityEngine.Video;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#endif

/* Note: animations are called via the controller for both the character and capsule using animator null checks
 */

namespace DotGalacticos
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("Move speed of the character in m/s")]
        public float MoveSpeed = 2.0f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 5.335f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        [Tooltip("Hareket girişini yumuşatma hızını ayarlayın")]
        public float SmoothInputSpeed = 0.2f;

        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;

        [Range(0, 1)]
        public float FootstepAudioVolume = 0.5f;

        [Range(0, 1)]
        public float DieAudioVolume = 0.5f;

        [Range(0, 1)]
        public float HurtAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.2f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Header("Death Video")]
        [Tooltip("GameObject with VideoPlayer component for death sequence")]
        public GameObject deathVideoObject;

        [Tooltip("UI RawImage to display the death video (optional)")]
        public UnityEngine.UI.RawImage deathVideoRawImage;

        private VideoPlayer videoPlayer;

        [Space(10)]
        [Tooltip(
            "Time required to pass before being able to jump again. Set to 0f to instantly jump again"
        )]
        public float JumpTimeout = 0.50f;

        [Tooltip(
            "Time required to pass before entering the fall state. Useful for walking down stairs"
        )]
        public float FallTimeout = 0.15f;

        [Header("Player Grounded")]
        [Tooltip(
            "If the character is grounded or not. Not part of the CharacterController built in grounded check"
        )]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip(
            "The radius of the grounded check. Should match the radius of the CharacterController"
        )]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("Cinemachine")]
        [Tooltip(
            "The follow target set in the Cinemachine Virtual Camera that the camera will follow"
        )]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees can you move the camera up")]
        public float TopClamp = 85.0f;

        [Tooltip("How far in degrees can you move the camera down")]
        public float BottomClamp = -85.0f;

        [Tooltip("Fare / sağ çubuk hassasiyeti. 1 varsayılan, büyüdükçe kamera hızlanır")]
        public float LookSensitivity = 1.0f;

        [Tooltip(
            "Additional degress to override the camera. Useful for fine tuning camera position when locked"
        )]
        public float CameraAngleOverride = 0.0f;

        [Tooltip("For locking the camera position on all axis")]
        public bool LockCameraPosition = false;

        [SerializeField]
        AnimationCurve dodgeCurve;

        [SerializeField]
        AnimationCurve jumpAwayCurve;

        [SerializeField]
        AudioClip dodgeAuido;

        [SerializeField]
        AudioClip[] DieAudioClips;

        [SerializeField]
        AudioClip[] HurtAudioClips;

        // bool isDodging;
        bool isJumpAway;
        float dodgeTimer;
        // Sadece ileri doğru koşulur; nişan alırken ve ateş ederken yürüyüşe düşülür.
        public bool isRunning =>
            _input != null
            && _shootController != null
            && _input.sprint
            && Pace >= 1f
            && _input.move.y > 0.1f
            && !_shootController.isAiming
            && !_shootController.IsFiring;

        // cinemachine
        private float _cinemachineTargetYaw;
        private float _cinemachineTargetPitch;

        // player
        private float _speed;
        private float _verticalVelocity;
        private float _terminalVelocity = 53.0f;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        // animation IDs
        private int _animIDSpeedX;
        private int _animIDSpeedZ;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;
        private float _nextFootstepTime;

        //Door Interaction
        [Tooltip("Kapıya bu kadar yakından bakınca E ile açılır (metre)")]
        [SerializeField]
        private float doorReach = 2.2f;

        // Player, Bones, Streaming Volumes, Music Area, MiniMap ve Icons katmanları bakışı kesmesin.
        private const int DoorLookMask =
            ~((1 << 6) | (1 << 10) | (1 << 12) | (1 << 13) | (1 << 14) | (1 << 15));

        private DoorController currentDoor; // Şu an baktığımız kapı
        private CorpseLoot currentCorpse; // Şu an baktığımız, üstü aranabilir ceset
        private GunPickup currentGun; // Şu an baktığımız, yerdeki silah
        private string gunPrompt;
        private PlayerGunSelector _guns;
        private string lootMessage;
        private float lootMessageUntil;
        private const float CorpseReach = 2.4f;
        private InteractPrompt doorPrompt;
#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        public StarterAssetsInputs _input;
        private FirstPersonView _firstPersonView;
        private ShootController _shootController;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;
        private bool _isDying = false;
        private bool _worldReady = false;

        public bool IsAiming { get; set; }

        //Animation Rig Variables
        private Rig _aimRig;
        private float targetWeight; // Hedef ağırlık
        private float currentWeight; // Mevcut ağırlık
        private float weightChangeRate = 5f; // Ağırlık değişim hızı

        private bool IsCurrentDeviceMouse
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return _playerInput.currentControlScheme == "KeyboardMouse";
#else
                return false;
#endif
            }
        }

        private void Awake()
        {
            _firstPersonView = GetComponent<FirstPersonView>();
        }

        private void Start()
        {
            _cinemachineTargetYaw = transform.eulerAngles.y;
            _shootController = GetComponent<ShootController>();
            _hasAnimator = TryGetComponent(out _animator);
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<StarterAssetsInputs>();
            _aimRig = GameObject.Find("Aim Rig").GetComponent<Rig>();

            // Initialize VideoPlayer reference if deathVideoObject is assigned
            if (deathVideoObject != null)
            {
                videoPlayer = deathVideoObject.GetComponent<VideoPlayer>();
                if (videoPlayer != null)
                {
                    // Add completion event listener
                    videoPlayer.loopPointReached += OnVideoFinished;

                    // Initially make sure the video is not playing
                    videoPlayer.Stop();

                    // Configure the RawImage as the target texture display if available
                    if (deathVideoRawImage != null)
                    {
                        // Set the video to render to the RawImage texture
                        videoPlayer.targetTexture = new RenderTexture(
                            (int)videoPlayer.clip.width,
                            (int)videoPlayer.clip.height,
                            24
                        );
                        deathVideoRawImage.texture = videoPlayer.targetTexture;

                        // Hide RawImage initially
                        deathVideoRawImage.gameObject.SetActive(false);
                    }
                }
            }

#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
#else
            Debug.LogError(
                "Starter Assets package is missing dependencies. Please use Tools/Starter Assets/Reinstall Dependencies to fix it"
            );
#endif

            AssignAnimationIDs();
            Keyframe dodge_lastFrame = dodgeCurve[dodgeCurve.length - 1];
            dodgeTimer = dodge_lastFrame.time;
            // reset our timeouts on start
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;

            // Time.timeScale = 0f;
        }

        private void Update()
        {
            // Don't process movement if dying
            if (_isDying)
            {
                currentDoor = null;
                ShowDoorPrompt();
                return;
            }

            // Zemin (SinsCity_Common) ayrı bir sahneden sonradan yükleniyor.
            // Yüklenmeden yerçekimi uygulanırsa oyuncu dünyanın altına düşer.
            if (!_worldReady)
            {
                if (
                    StreamingManager.Instance != null
                    && !StreamingManager.Instance.IsInitialLoadDone
                )
                    return;

                _worldReady = true;
            }

            _hasAnimator = TryGetComponent(out _animator);

            Look();
            JumpAndGravity();
            GroundedCheck();
            if (isJumpAway == false)
                Move();

            //Dodge();
            FindDoor();

            UpdateAimRigWeight();
        }

        // CharacterController açıkken transform.position ataması ezilebilir, bu yüzden kapatıp taşıyoruz.
        public void Teleport(Vector3 position)
        {
            _controller.enabled = false;
            transform.position = position;
            _controller.enabled = !_isDying;
            _verticalVelocity = 0f;
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeedX = Animator.StringToHash("Speed X");
            _animIDSpeedZ = Animator.StringToHash("Speed Z");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
        }

        private void GroundedCheck()
        {
            // set sphere position, with offset
            Vector3 spherePosition = new Vector3(
                transform.position.x,
                transform.position.y - GroundedOffset,
                transform.position.z
            );
            Grounded = Physics.CheckSphere(
                spherePosition,
                GroundedRadius,
                GroundLayers,
                QueryTriggerInteraction.Ignore
            );

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        // Bakış yönü: vücut sağa sola kamerayla birlikte döner, yukarı aşağı bakışı sadece kamera yapar.
        private void Look()
        {
            // Menü açıkken (zaman durmuşken) fare kamerayı çevirmesin
            if (
                Time.timeScale > 0f
                && _input.look.sqrMagnitude >= _threshold * _threshold
                && !LockCameraPosition
            )
            {
                //Don't multiply mouse input by Time.deltaTime;
                float deltaTimeMultiplier = IsCurrentDeviceMouse ? 1.0f : Time.deltaTime;

                // Nişan alırken görüş daraldığı için hassasiyet de aynı oranda düşer
                float sensitivity =
                    LookSensitivity
                    * GameSettings.Sensitivity
                    * deltaTimeMultiplier
                    * (_firstPersonView != null ? _firstPersonView.ZoomFactor : 1f);

                _cinemachineTargetYaw += _input.look.x * sensitivity;
                _cinemachineTargetPitch += _input.look.y * sensitivity;
            }

            // clamp our rotations so our values are limited 360 degrees
            _cinemachineTargetYaw = ClampAngle(
                _cinemachineTargetYaw,
                float.MinValue,
                float.MaxValue
            );
            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

            transform.rotation = Quaternion.Euler(0.0f, _cinemachineTargetYaw, 0.0f);

            // Cinemachine will follow this target
            CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(
                _cinemachineTargetPitch + CameraAngleOverride,
                0.0f,
                0.0f
            );
        }

        // Hızlanma ve durma süreleri (saniye)
        private const float StartSmoothTime = 0.17f;
        private const float StopSmoothTime = 0.13f;

        // Nişan alırken yürüyüş bu kadar yavaşlar
        private const float AimPace = 0.7f;

        // Vuruşta düşmana atılma (dünya uzayı, m/sn); yürüme hızına eklenir
        public Vector3 Lunge { get; set; }

        // Blok tutarken, birini tutarken ve sersemken yavaşlar; 1 normal. Eğilmek ayrıca yavaşlatır.
        public float Pace
        {
            get => pace * StancePace;
            set => pace = value;
        }
        private float pace = 1f;

        // Eğilme ve atlayışın hızı (PlayerMoves); 1 ayakta
        public float StancePace { get; set; } = 1f;

        // Atlayış sırasında hareketi tuşlar değil bu hız belirler (dünya uzayı, m/sn)
        public bool IsLeaping { get; set; }
        public Vector3 LeapVelocity { get; set; }
        public float VerticalVelocity => _verticalVelocity;

        // Koşarak vuruşta sıçrama (metre); havadayken yenisi olmaz
        public void Hop(float height)
        {
            if (Grounded)
                _verticalVelocity = Mathf.Sqrt(height * -2f * Gravity);
        }

        // Yürüme tuşlarının gösterdiği yön (dünya uzayı); basılmıyorsa sıfır
        public Vector3 MoveDirection =>
            _input == null || _input.move == Vector2.zero
                ? Vector3.zero
                : transform.rotation * new Vector3(_input.move.x, 0f, _input.move.y).normalized;

        // Bakışı hedefe doğru çevirir (derece)
        public void Turn(float yaw, float pitch)
        {
            _cinemachineTargetYaw += yaw;
            _cinemachineTargetPitch += pitch;
        }

        private Vector2 _planarVelocity;
        private Vector2 _planarAcceleration;
        private Vector2 _animationVelocity;

        private void Move()
        {
            float targetSpeed = isRunning && Pace >= 1f ? SprintSpeed : MoveSpeed * Pace * (IsAiming ? AimPace : 1f);
            if (_input.move == Vector2.zero)
                targetSpeed = 0.0f;

            // Input miktarını hesapla
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;

            // Hareket yönü: W ileri, S geri, A ve D yana. Vücut zaten bakış yönüne dönük.
            // Hız ve yön birlikte yumuşar: tuş bırakılınca ya da yön değişince hareket kesilmez.
            Vector2 targetVelocity = _input.move.normalized * (targetSpeed * inputMagnitude);
            _planarVelocity = Vector2.SmoothDamp(
                _planarVelocity,
                targetVelocity,
                ref _planarAcceleration,
                targetSpeed > 0f ? StartSmoothTime : StopSmoothTime
            );
            _speed = _planarVelocity.magnitude;

            Vector3 moveVelocity =
                transform.rotation * new Vector3(_planarVelocity.x, 0f, _planarVelocity.y);
            _controller.Move(
                ((IsLeaping ? LeapVelocity : moveVelocity + Lunge) + new Vector3(0.0f, _verticalVelocity, 0.0f)) * Time.deltaTime
            );

            // Animasyon gerçek hıza uyar; duvara dayanınca bacaklar yerinde koşmaz.
            if (_hasAnimator && Time.deltaTime > 0f)
            {
                // Atlarken ve yerde yatarken bacaklar koşmaz
                Vector3 velocity = IsLeaping
                    ? Vector3.zero
                    : transform.InverseTransformDirection(_controller.velocity);
                _animationVelocity = Vector2.Lerp(
                    _animationVelocity,
                    new Vector2(velocity.x, velocity.z),
                    1f - Mathf.Exp(-14f * Time.deltaTime)
                );
                _animator.SetFloat(_animIDSpeedX, _animationVelocity.x);
                _animator.SetFloat(_animIDSpeedZ, _animationVelocity.y);
                _animator.SetFloat(_animIDMotionSpeed, StepRate(_animationVelocity));
            }
        }

        // Ayakların yerde kaymaması için adımların oynatma hızı. Yürüme ağacındaki klipler kendi
        // doğal hızlarına (m/sn) yerleştirildi; ağaç bu hızlar arasında 1 ile oynar.
        private static float StepRate(Vector2 velocity)
        {
            const float runSpeed = 3.5f;
            const float idleLength = 5.28f;
            const float walkLength = 1.1f;

            float speed = velocity.magnitude;
            if (speed > runSpeed)
                return speed / runSpeed;

            // Yürümeye başlarken uzun bekleme klibi karışımı yavaşlatır, onu dengele.
            Vector2 direction = speed > 0.01f ? velocity / speed : Vector2.zero;
            float walkSpeed = new Vector2(
                direction.x * 0.47f,
                direction.y * (direction.y > 0f ? 1.45f : 0.87f)
            ).magnitude;
            float walking = walkSpeed > 0f ? Mathf.Clamp01(speed / walkSpeed) : 0f;
            float balance = Mathf.Lerp(idleLength / walkLength, 1f, walking);
            return Mathf.Lerp(1f, balance, walking * 5f);
        }

        private void UpdateAimRigWeight()
        {
            // Koşma durumuna göre Aim Rig ağırlığını güncelle
            if (isRunning)
            {
                // Koşarken ağırlığı 0'a doğru azalt
                targetWeight = Mathf.Lerp(currentWeight, 0f, Time.deltaTime * weightChangeRate);
            }
            else
            {
                // Koşmadığında ağırlığı 1'e doğru artır
                targetWeight = Mathf.Lerp(currentWeight, 1f, Time.deltaTime * weightChangeRate);
            }

            // Ağırlığı güncelle
            currentWeight = targetWeight;
            _aimRig.weight = currentWeight;
        }

        // Göz hizasından bakılan kapıyı bulur ve ekranda E ipucunu gösterir.
        private void FindDoor()
        {
            currentDoor = null;
            Transform eye = CinemachineCameraTarget.transform;
            if (
                Time.timeScale > 0f
                && Physics.SphereCast(
                    eye.position,
                    0.12f,
                    eye.forward,
                    out RaycastHit hit,
                    doorReach,
                    DoorLookMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                currentDoor = hit.collider.GetComponentInParent<DoorController>();
            // Cesedin yanındaki silah önce gelir; alınınca sıra cesede geçer
            currentGun = null;
            gunPrompt = null;
            if (currentDoor == null && Time.timeScale > 0f && !_isDying)
            {
                if (_guns == null)
                    TryGetComponent(out _guns);
                currentGun = GunPickup.Find(eye, CorpseReach, out _);
                if (currentGun != null && _guns != null)
                    gunPrompt = _guns.PromptFor(currentGun);
                if (gunPrompt == null)
                    currentGun = null;
            }
            currentCorpse =
                currentDoor == null && currentGun == null && Time.timeScale > 0f && !_isDying
                    ? CorpseLoot.Find(eye, CorpseReach)
                    : null;

            ShowDoorPrompt();
        }

        private void ShowDoorPrompt()
        {
            if (doorPrompt == null)
            {
                if (currentDoor == null && currentGun == null && currentCorpse == null)
                    return;
                doorPrompt = InteractPrompt.Create();
            }

            string text = null;
            if (currentDoor != null)
                text = currentDoor.IsOpen ? "[E] Close" : "[E] Open";
            else if (Time.time < lootMessageUntil)
                text = lootMessage;
            else if (currentGun != null)
                text = gunPrompt;
            else if (currentCorpse != null)
                text = "[E] Search body";
            doorPrompt.Show(text);
        }

#if ENABLE_INPUT_SYSTEM
        // PlayerInput bu mesajı "Interact" (E) basılınca gönderir.
        public void OnInteract(InputValue value)
        {
            if (!value.isPressed || _isDying || Time.timeScale <= 0f)
                return;
            if (currentDoor != null)
                currentDoor.ToggleDoor(transform.position);
            else if (currentGun != null)
            {
                _guns.Take(currentGun);
                currentGun = null;
                lootMessageUntil = 0f;
            }
            else if (currentCorpse != null)
            {
                lootMessage = currentCorpse.TakeAll(gameObject);
                lootMessageUntil = Time.time + 1.8f;
            }
        }
#endif

        IEnumerator JumpAwayRoutine(bool isRight)
        {
            FootstepAudioVolume = PlayerPrefs.GetFloat("SFXVolume") * 0.5f;
            if (isJumpAway)
                yield break; // Eğer zaten jumping durumundaysak, işlemi durdur

            if (isRight)
            {
                _animator.SetTrigger("JumpAwayRight");
                _controller.center = new Vector3(0, 0.25f, 0f);
                _controller.height = 0.72f;
            }
            else
            {
                _animator.SetTrigger("JumpAwayLeft");
                _controller.center = new Vector3(0, 0.25f, 0f);
                _controller.height = 0.72f;
            }
            isJumpAway = true;

            _shootController.DodgeIK(0f);

            float timer = 0;
            AudioSource.PlayClipAtPoint(
                dodgeAuido,
                transform.TransformPoint(_controller.center),
                FootstepAudioVolume
            );

            while (timer < dodgeTimer)
            {
                float curveSpeed = jumpAwayCurve.Evaluate(timer);

                Vector3 dir = (isRight ? transform.right : -transform.right);

                Vector3 moveVector =
                    dir * (_speed * Time.deltaTime * curveSpeed)
                    + new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime;
                _controller.Move(moveVector);
                timer += Time.deltaTime;
                yield return null;
            }

            // Atlamadan sonra durumu sıfırla
        }

        public void SetJumpingBool()
        {
            if (isJumpAway == true)
            {
                _shootController.DodgeIK(1f);
                _controller.height = 1.8f;
                _controller.center = new Vector3(0f, 0.9f, 0f);

                isJumpAway = false;
            }
        }

        private void JumpAndGravity()
        {
            if (Grounded)
            {
                // reset the fall timeout timer
                _fallTimeoutDelta = FallTimeout;

                // update animator if using character
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                // stop our velocity dropping infinitely when grounded
                if (_verticalVelocity < 0.0f)
                {
                    _verticalVelocity = -2f;
                }

                // Jump
                if (_input.jump && _jumpTimeoutDelta <= 0.0f)
                {
                    // the square root of H * -2 * G = how much velocity needed to reach desired height
                    _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);

                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDJump, true);
                    }
                }

                // jump timeout
                if (_jumpTimeoutDelta >= 0.0f)
                {
                    _jumpTimeoutDelta -= Time.deltaTime;
                }
            }
            else
            {
                // reset the jump timeout timer
                _jumpTimeoutDelta = JumpTimeout;

                // fall timeout
                if (_fallTimeoutDelta >= 0.0f)
                {
                    _fallTimeoutDelta -= Time.deltaTime;
                }
                else
                {
                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDFreeFall, true);
                    }
                }

                // if we are not grounded, do not jump
                _input.jump = false;
            }

            // apply gravity over time if under terminal (multiply by delta time twice to linearly speed up over time)
            if (_verticalVelocity < _terminalVelocity)
            {
                _verticalVelocity += Gravity * Time.deltaTime;
            }
        }

        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f)
                lfAngle += 360f;
            if (lfAngle > 360f)
                lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            if (Grounded)
                Gizmos.color = transparentGreen;
            else
                Gizmos.color = transparentRed;

            // when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
            Gizmos.DrawSphere(
                new Vector3(
                    transform.position.x,
                    transform.position.y - GroundedOffset,
                    transform.position.z
                ),
                GroundedRadius
            );
        }

        private void OnFootStep(AnimationEvent animationEvent)
        {
            FootstepAudioVolume = PlayerPrefs.GetFloat("SFXVolume") * 0.5f;
            // Yürüme ve koşma karışırken iki klip de aynı adımı bildirir, bir kez çalsın.
            if (animationEvent.animatorClipInfo.weight > 0.3f && Time.time > _nextFootstepTime)
            {
                if (FootstepAudioClips.Length > 0)
                {
                    _nextFootstepTime = Time.time + 0.15f;
                    var index = Random.Range(0, FootstepAudioClips.Length);
                    AudioSource.PlayClipAtPoint(
                        FootstepAudioClips[index],
                        transform.TransformPoint(_controller.center),
                        FootstepAudioVolume
                    );
                }
            }
        }

        private void OnDieSound(AnimationEvent animationEvent)
        {
            DieAudioVolume = PlayerPrefs.GetFloat("SFXVolume") * 0.5f;
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                if (DieAudioClips.Length > 0)
                {
                    var index = Random.Range(0, DieAudioClips.Length);
                    AudioSource.PlayClipAtPoint(
                        DieAudioClips[index],
                        transform.TransformPoint(_controller.center),
                        DieAudioVolume
                    );
                }
            }
        }

        private void OnHurtSound(AnimationEvent animationEvent)
        {
            HurtAudioVolume = PlayerPrefs.GetFloat("SFXVolume") * 0.5f;
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                if (HurtAudioClips.Length > 0)
                {
                    var index = Random.Range(0, HurtAudioClips.Length);
                    AudioSource.PlayClipAtPoint(
                        HurtAudioClips[index],
                        transform.TransformPoint(_controller.center),
                        HurtAudioVolume
                    );
                }
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            FootstepAudioVolume = PlayerPrefs.GetFloat("SFXVolume") * 0.5f;
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                AudioSource.PlayClipAtPoint(
                    LandingAudioClip,
                    transform.TransformPoint(_controller.center),
                    FootstepAudioVolume
                );
            }
        }

        // Video bittiğinde çağrılacak metod
        private void OnVideoFinished(VideoPlayer vp)
        {
            // Video tamamlandığında StartMenu sahnesine geç
            if (_isDying)
            {
                // RawImage'i gizle (eğer kullanılıyorsa)
                if (deathVideoRawImage != null)
                {
                    deathVideoRawImage.gameObject.SetActive(false);
                }

                SceneManager.LoadScene("StartMenu");
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
        }

        // Ölüm actions burada oluyor.
        public void Die()
        {
            // Video yoksa doğrudan Dying metodunu çağır
            Invoke("Dying", 1f);
        }

        public void Dying()
        {
            // Eğer zaten ölüyorsa işlem yapma
            if (_isDying)
                return;

            _isDying = true;

            // Eğer video player varsa
            if (videoPlayer != null)
            {
                // Input'u devre dışı bırak
                if (_input != null)
                {
                    _input.enabled = false;
                }

                // Karakter kontrollerini devre dışı bırak
                if (_controller != null)
                {
                    _controller.enabled = false;
                }

                // VideoPlayer'ı görünür ve aktif hale getir (gerekiyorsa)
                if (deathVideoObject != null && !deathVideoObject.activeSelf)
                {
                    deathVideoObject.SetActive(true);
                }

                // RawImage'i etkinleştir (eğer kullanılıyorsa)
                if (deathVideoRawImage != null)
                {
                    deathVideoRawImage.gameObject.SetActive(true);
                }

                // Videoyu oynat
                videoPlayer.Play();

                // Fare imlecini görünür yap
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
        }
    }
}
