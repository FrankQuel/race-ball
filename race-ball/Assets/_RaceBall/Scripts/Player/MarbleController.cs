using RaceBall.StageTwo;
using UnityEngine;
using UnityEngine.InputSystem;

// The imported track scenes resolve this script through its original GUID.
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public sealed class MarbleController : MonoBehaviour
{
    public Rigidbody RB;
    [Min(0)] public float moveSpeed = 25f;
    [Min(0)] public float airSpeed = 12f;
    [Min(0)] public float jumpAmount = 9f;
    [Min(1)] public float gravityScale = 6f;
    public LayerMask groundLayer;
    public Transform bottom;
    public Transform cam;
    [SerializeField, Min(.1f)] private float groundCheckRadius = 1.1f;

    private Vector2 drive;
    private bool jumpQueued;
    private RaceBall.Gameplay.TrackMover riding;
    private Vector3 platformVelocity;

    public static Vector2 ReadDrive()
    {
        Gamepad pad = Gamepad.current;
        Vector2 keyboard = new(
            Axis(RaceInputs.Held(RaceInputs.Command.Right), RaceInputs.Held(RaceInputs.Command.Left)),
            Axis(RaceInputs.Held(RaceInputs.Command.Forward), RaceInputs.Held(RaceInputs.Command.Back)));
        return keyboard != Vector2.zero ? keyboard : pad?.leftStick.ReadValue() ?? Vector2.zero;
    }

    public static bool ReadJump() => RaceInputs.Pressed(RaceInputs.Command.Jump) || Gamepad.current?.buttonSouth.wasPressedThisFrame == true;

    private void Update()
    {
        drive = ReadDrive();
        if (ReadJump()) jumpQueued = true;
    }

    private void FixedUpdate()
    {
        Transform view = cam != null ? cam : Camera.main?.transform;
        float yaw = view != null ? view.eulerAngles.y : 0f;
        ApplyDrive(Quaternion.Euler(0f, yaw, 0f) * new Vector3(drive.x, 0f, drive.y), jumpQueued);
        jumpQueued = false;
    }

    public void ApplyDrive(Vector3 worldDirection, bool jump)
    {
        bool grounded = Physics.CheckSphere(RB.position, groundCheckRadius, groundLayer, QueryTriggerInteraction.Ignore);
        CarryOnPlatform(grounded);
        if (worldDirection.sqrMagnitude > .01f)
            RB.AddForce(worldDirection.normalized * (grounded ? moveSpeed : airSpeed));
        if (jump && grounded)
            RB.AddForce(Vector3.up * jumpAmount, ForceMode.Impulse);
        RB.AddForce(Physics.gravity * ((gravityScale - 1f) * RB.mass));
    }

    private void CarryOnPlatform(bool grounded)
    {
        if (!grounded || !Physics.Raycast(RB.position, Vector3.down, out RaycastHit contact,
            groundCheckRadius + .12f, groundLayer, QueryTriggerInteraction.Ignore)
            || contact.rigidbody == null || !contact.rigidbody.TryGetComponent(out RaceBall.Gameplay.TrackMover platform)
            || !platform.IsShuttle)
        {
            riding = null;
            return;
        }

        Vector3 velocity = platform.SurfaceVelocity;
        if (platform == riding) RB.linearVelocity += velocity - platformVelocity;
        riding = platform;
        platformVelocity = velocity;
    }

    public void ClearInput()
    {
        drive = Vector2.zero;
        jumpQueued = false;
    }

    private void OnDisable() => ClearInput();

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
}

