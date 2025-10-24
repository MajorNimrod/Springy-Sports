using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class SpringMovement : MonoBehaviour
{
    [Header("Refs")]
    public Transform springModel; // Visual child ONLY (no collider)

    [Header("Launch (arc)")]
    public float chargePower = 15f;
    public float upwardBoost = 6f;
    public float maxSpeed = 20f;

    [Header("Input")]
    public KeyCode launchKey = KeyCode.Space;

    [Header("Fake Bend / Squash")]
    public float preTiltDeg = 25f;        // how much to tilt forward before launch (pitch only, no yaw)
    public float tiltSpeed = 8f;          // how quickly we tilt to/from target
    public float squashAmount = 0.35f;    // 0..1 shrink on Y when "charging"
    public float squashSpeed = 10f;       // how fast the scale animates

    [Header("Grounding")]
    public LayerMask groundMask = ~0;
    public float groundSnapExtra = 0.02f;   // extra lift so we don't clip

    Rigidbody rb;
    CapsuleCollider cap;
    Vector3 inputDirXZ;

    Vector3 visualDefaultScale;
    Quaternion visualDefaultRot;   // local-space rest rotation of the visual

    float squash01;
    Quaternion targetTiltLocal;    // local-space tilt target (no yaw)

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        cap = GetComponent<CapsuleCollider>();

        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        if (springModel)
        {
            visualDefaultScale = springModel.localScale;
            visualDefaultRot = springModel.localRotation;
        }
    }

    void Start()
    {
        SnapCapsuleToGround();
        AlignVisualBaseToCapsuleBottom();
    }

    void Update()
    {
        // Input direction (XZ)
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        inputDirXZ = new Vector3(h, 0f, v).normalized;

        // ---- BEND WITHOUT YAW ----
        if (springModel)
        {
            if (inputDirXZ.sqrMagnitude > 1e-4f && preTiltDeg > 0f)
            {
                // World-space bend axis (perpendicular to Up and desired dir)
                Vector3 bendAxisWorld = Vector3.Cross(Vector3.up, inputDirXZ).normalized;
                // Build a world-space target rotation that pitches by preTiltDeg around that axis,
                // but DOES NOT change yaw. We do this by applying the bend in world space, then
                // converting to local space relative to the Player.
                Quaternion baseWorld = transform.rotation * visualDefaultRot;               // visual's rest in world
                Quaternion bendWorld = Quaternion.AngleAxis(preTiltDeg, bendAxisWorld);     // pitch only
                Quaternion targetWorld = bendWorld * baseWorld;                             // pitched world rot

                // Convert world target back to LOCAL target
                targetTiltLocal = Quaternion.Inverse(transform.rotation) * targetWorld;
            }
            else
            {
                targetTiltLocal = visualDefaultRot; // back to rest
            }

            // Smoothly move local rotation toward the local target (no yaw introduced)
            springModel.localRotation = Quaternion.Slerp(
                springModel.localRotation,
                targetTiltLocal,
                Mathf.Clamp01(Time.deltaTime * tiltSpeed)
            );
        }
        // ---- END BEND WITHOUT YAW ----

        // Charge visual squash
        bool charging = Input.GetKey(launchKey) && IsGrounded();
        float targetSquash = charging ? 1f : 0f;
        squash01 = Mathf.MoveTowards(squash01, targetSquash, Time.deltaTime * squashSpeed);
        ApplySquashVisual(squash01);

        // Launch on key press
        if (Input.GetKeyDown(launchKey))
            TryLaunch();
    }

    void TryLaunch()
    {
        if (inputDirXZ.sqrMagnitude < 0.0001f) return;

        Vector3 launch = inputDirXZ * chargePower + Vector3.up * upwardBoost;

        rb.velocity = Vector3.zero;
        rb.AddForce(launch, ForceMode.VelocityChange);

        // partial un-squash rebound
        squash01 = Mathf.Clamp01(squash01 - 0.5f);
        ApplySquashVisual(squash01);

        // Clamp horizontal velocity
        Vector3 hv = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
        if (hv.magnitude > maxSpeed)
        {
            hv = hv.normalized * maxSpeed;
            rb.velocity = new Vector3(hv.x, rb.velocity.y, hv.z);
        }
    }

    bool IsGrounded()
    {
        float bottomY = CapsuleBottomWorldY();
        Vector3 origin = new Vector3(transform.position.x, bottomY + 0.05f, transform.position.z);
        return Physics.Raycast(origin, Vector3.down, 0.1f + groundSnapExtra, groundMask, QueryTriggerInteraction.Ignore);
    }

    void SnapCapsuleToGround()
    {
        Vector3 start = transform.position + Vector3.up * 2f;
        float castDist = 5f;
        if (Physics.SphereCast(start, cap.radius * 0.95f, Vector3.down, out RaycastHit hit, castDist, groundMask, QueryTriggerInteraction.Ignore))
        {
            float bottomToCenter = cap.height * 0.5f - cap.radius;
            float desiredY = hit.point.y + bottomToCenter + cap.radius + groundSnapExtra;
            transform.position = new Vector3(transform.position.x, desiredY, transform.position.z);
        }
    }

    float CapsuleBottomWorldY()
    {
        float bottomToCenter = cap.height * 0.5f - cap.radius;
        return transform.position.y - bottomToCenter;
    }

    void AlignVisualBaseToCapsuleBottom()
    {
        if (!springModel) return;

        var mf = springModel.GetComponent<MeshFilter>();
        if (mf && mf.sharedMesh)
        {
            Bounds lb = mf.sharedMesh.bounds;
            float meshLocalMinY = lb.min.y * springModel.localScale.y;
            float capBottomLocalY = -(cap.height * 0.5f - cap.radius);
            Vector3 lp = springModel.localPosition;
            lp.y = capBottomLocalY - meshLocalMinY;
            springModel.localPosition = lp;
        }
        else
        {
            Vector3 lp = springModel.localPosition;
            lp.y = cap.height * 0.5f;
            springModel.localPosition = lp;
        }
    }

    void ApplySquashVisual(float t)
    {
        if (!springModel) return;

        float y = Mathf.Lerp(1f, 1f - Mathf.Clamp01(squashAmount), t);
        float xz = 1f / Mathf.Sqrt(Mathf.Max(0.0001f, y));
        springModel.localScale = new Vector3(visualDefaultScale.x * xz,
                                             visualDefaultScale.y * y,
                                             visualDefaultScale.z * xz);
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (!cap) cap = GetComponent<CapsuleCollider>();
        Gizmos.color = Color.cyan;
        float bottomY = Application.isPlaying ? CapsuleBottomWorldY() : transform.position.y - (cap.height * 0.5f - cap.radius);
        Gizmos.DrawWireSphere(new Vector3(transform.position.x, bottomY, transform.position.z), cap.radius);
    }
#endif
}
