using UnityEngine;
using UnityEngine.Rendering;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Zero-GC circling sky ravens/crows above the moonlit forest canopy.
    /// Renders clean low-poly stylized wing silhouettes with organic flap-and-glide rhythm
    /// and automatic camera distance culling. No external asset dependencies.
    /// </summary>
    [DisallowMultipleComponent]
    public class ForestSkyCrows : MonoBehaviour
    {
        [System.Serializable]
        public struct FlockCircle
        {
            public Vector3 center;
            public float radiusX;
            public float radiusZ;
            public float heightAboveCenter;
            public int birdCount;
            public float angularSpeed;
            public bool clockwise;
        }

        [Header("Flock Rings")]
        [SerializeField] private FlockCircle[] circles = new FlockCircle[]
        {
            new FlockCircle { center = new Vector3(0f, 0f, 45f),   radiusX = 24f, radiusZ = 18f, heightAboveCenter = 20f, birdCount = 4, angularSpeed = 0.24f, clockwise = true },
            new FlockCircle { center = new Vector3(-28f, 0f, 96f), radiusX = 22f, radiusZ = 20f, heightAboveCenter = 23f, birdCount = 4, angularSpeed = 0.21f, clockwise = false },
            new FlockCircle { center = new Vector3(6f, 0f, 178f),  radiusX = 28f, radiusZ = 22f, heightAboveCenter = 24f, birdCount = 5, angularSpeed = 0.26f, clockwise = true },
        };

        [Header("Visual & Culling")]
        [SerializeField] private float birdScale = 0.95f;
        [SerializeField] private float cullDistance = 125f;
        [SerializeField] private Color featherColor = new Color(0.055f, 0.068f, 0.092f, 1f);

        private struct BirdState
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public int circleIndex;
            public float angle;
            public float speedMul;
            public float radiusOffset;
            public float heightOffset;
            public float bobPhase;
            public float flapTimer;
            public float flapPhase;
            public bool gliding;
            public float stateDuration;
        }

        private BirdState[] _birds;
        private Camera _cachedCam;
        private float _cullDistSq;
        private Mesh _bodyMesh;
        private Mesh _leftWingMesh;
        private Mesh _rightWingMesh;
        private Material _ravenMat;

        private void Awake()
        {
            _cullDistSq = cullDistance * cullDistance;
            BuildSharedAssets();
            SpawnBirds();
        }

        private void OnDestroy()
        {
            if (_bodyMesh != null) Destroy(_bodyMesh);
            if (_leftWingMesh != null) Destroy(_leftWingMesh);
            if (_rightWingMesh != null) Destroy(_rightWingMesh);
            if (_ravenMat != null) Destroy(_ravenMat);
        }

        private void Update()
        {
            if (_birds == null || _birds.Length == 0)
                return;

            if (_cachedCam == null)
                _cachedCam = Camera.main;

            Vector3 camPos = _cachedCam != null ? _cachedCam.transform.position : Vector3.zero;
            bool hasCam = _cachedCam != null;
            float dt = Time.deltaTime;
            if (dt <= 0f || dt > 0.1f)
                return;

            for (int i = 0; i < _birds.Length; i++)
            {
                ref BirdState b = ref _birds[i];
                if (b.root == null)
                    continue;

                FlockCircle c = circles[b.circleIndex];
                float dir = c.clockwise ? -1f : 1f;
                b.angle += dir * c.angularSpeed * b.speedMul * dt;

                float rx = c.radiusX + b.radiusOffset;
                float rz = c.radiusZ + b.radiusOffset;
                float cosA = Mathf.Cos(b.angle);
                float sinA = Mathf.Sin(b.angle);

                float yBob = Mathf.Sin(b.angle * 2f + b.bobPhase) * 1.15f;
                Vector3 pos = new Vector3(
                    c.center.x + cosA * rx,
                    c.center.y + c.heightAboveCenter + b.heightOffset + yBob,
                    c.center.z + sinA * rz);

                if (hasCam)
                {
                    Vector3 diff = pos - camPos;
                    bool visible = (diff.x * diff.x + diff.z * diff.z) <= _cullDistSq;
                    if (b.root.gameObject.activeSelf != visible)
                        b.root.gameObject.SetActive(visible);
                    if (!visible)
                        continue;
                }

                // Tangent vector along ellipse
                Vector3 vel = new Vector3(-sinA * rx * dir, 0f, cosA * rz * dir);
                b.root.position = pos;
                if (vel.sqrMagnitude > 0.0001f)
                {
                    Quaternion look = Quaternion.LookRotation(vel.normalized, Vector3.up);
                    float bank = c.clockwise ? -18f : 18f;
                    b.root.rotation = look * Quaternion.Euler(0f, 0f, bank);
                }

                // Organic flap -> glide cycle
                b.flapTimer += dt;
                if (b.flapTimer >= b.stateDuration)
                {
                    b.flapTimer = 0f;
                    b.gliding = !b.gliding;
                    b.stateDuration = b.gliding ? Random.Range(2.1f, 4.4f) : Random.Range(1.2f, 2.4f);
                }

                float wingAngle;
                if (b.gliding)
                {
                    wingAngle = Mathf.Lerp(GetCurrentWingAngle(b.leftWing), 8f, dt * 5f);
                }
                else
                {
                    b.flapPhase += dt * 11.5f;
                    wingAngle = Mathf.Sin(b.flapPhase) * 34f;
                }

                if (b.leftWing != null)
                    b.leftWing.localRotation = Quaternion.Euler(0f, 0f, wingAngle);
                if (b.rightWing != null)
                    b.rightWing.localRotation = Quaternion.Euler(0f, 0f, -wingAngle);
            }
        }

        private static float GetCurrentWingAngle(Transform wing)
        {
            if (wing == null) return 0f;
            float z = wing.localEulerAngles.z;
            return z > 180f ? z - 360f : z;
        }

        private void BuildSharedAssets()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            _ravenMat = new Material(sh);
            _ravenMat.name = "Mat_SkyRaven_Runtime";
            if (_ravenMat.HasProperty("_BaseColor"))
                _ravenMat.SetColor("_BaseColor", featherColor);
            if (_ravenMat.HasProperty("_Color"))
                _ravenMat.SetColor("_Color", featherColor);
            _ravenMat.enableInstancing = true;

            // Low-poly dart body + tail wedge (double-sided triangles so visible from below)
            _bodyMesh = CreateDoubleSidedMesh("RavenBody",
                new Vector3[]
                {
                    new Vector3(0f, 0f, 0.55f),     // beak tip
                    new Vector3(-0.12f, 0f, 0.05f), // left torso
                    new Vector3(0.12f, 0f, 0.05f),  // right torso
                    new Vector3(-0.18f, 0f, -0.52f),// left tail
                    new Vector3(0.18f, 0f, -0.52f), // right tail
                    new Vector3(0f, 0.08f, 0.02f),  // dorsal ridge
                },
                new int[]
                {
                    0, 2, 1,
                    1, 2, 4,
                    1, 4, 3,
                    0, 5, 1,
                    0, 2, 5,
                    5, 2, 4,
                    5, 4, 3,
                    5, 3, 1
                });

            // Swept-back raven wings
            _leftWingMesh = CreateDoubleSidedMesh("RavenWingL",
                new Vector3[]
                {
                    new Vector3(0f, 0f, 0.16f),
                    new Vector3(0f, 0f, -0.18f),
                    new Vector3(-0.62f, 0.04f, 0.06f),
                    new Vector3(-0.54f, 0.02f, -0.22f),
                    new Vector3(-1.18f, 0.02f, -0.14f),
                },
                new int[]
                {
                    0, 1, 2,
                    1, 3, 2,
                    2, 3, 4
                });

            _rightWingMesh = CreateDoubleSidedMesh("RavenWingR",
                new Vector3[]
                {
                    new Vector3(0f, 0f, 0.16f),
                    new Vector3(0f, 0f, -0.18f),
                    new Vector3(0.62f, 0.04f, 0.06f),
                    new Vector3(0.54f, 0.02f, -0.22f),
                    new Vector3(1.18f, 0.02f, -0.14f),
                },
                new int[]
                {
                    0, 2, 1,
                    1, 2, 3,
                    2, 4, 3
                });
        }

        private static Mesh CreateDoubleSidedMesh(string name, Vector3[] verts, int[] tris)
        {
            int[] dbl = new int[tris.Length * 2];
            for (int i = 0; i < tris.Length; i += 3)
            {
                dbl[i] = tris[i];
                dbl[i + 1] = tris[i + 1];
                dbl[i + 2] = tris[i + 2];
                int rev = tris.Length + i;
                dbl[rev] = tris[i];
                dbl[rev + 1] = tris[i + 2];
                dbl[rev + 2] = tris[i + 1];
            }

            Mesh m = new Mesh { name = name };
            m.vertices = verts;
            m.triangles = dbl;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void SpawnBirds()
        {
            if (circles == null || circles.Length == 0)
                return;

            int total = 0;
            for (int c = 0; c < circles.Length; c++)
                total += Mathf.Max(0, circles[c].birdCount);

            _birds = new BirdState[total];
            int idx = 0;

            for (int c = 0; c < circles.Length; c++)
            {
                int count = Mathf.Max(0, circles[c].birdCount);
                for (int k = 0; k < count; k++)
                {
                    GameObject rootGo = new GameObject($"SkyRaven_{c}_{k}");
                    rootGo.transform.SetParent(transform, false);
                    float s = birdScale * Random.Range(0.84f, 1.18f);
                    rootGo.transform.localScale = new Vector3(s, s, s);

                    AttachMesh(rootGo, _bodyMesh);

                    GameObject lw = new GameObject("WingL");
                    lw.transform.SetParent(rootGo.transform, false);
                    lw.transform.localPosition = new Vector3(-0.08f, 0.01f, 0f);
                    AttachMesh(lw, _leftWingMesh);

                    GameObject rw = new GameObject("WingR");
                    rw.transform.SetParent(rootGo.transform, false);
                    rw.transform.localPosition = new Vector3(0.08f, 0.01f, 0f);
                    AttachMesh(rw, _rightWingMesh);

                    _birds[idx] = new BirdState
                    {
                        root = rootGo.transform,
                        leftWing = lw.transform,
                        rightWing = rw.transform,
                        circleIndex = c,
                        angle = (k / (float)count) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f),
                        speedMul = Random.Range(0.88f, 1.14f),
                        radiusOffset = Random.Range(-4.5f, 4.5f),
                        heightOffset = Random.Range(-2.2f, 3.2f),
                        bobPhase = Random.Range(0f, Mathf.PI * 2f),
                        flapTimer = Random.Range(0f, 2f),
                        flapPhase = Random.Range(0f, Mathf.PI * 2f),
                        gliding = (k % 2) == 0,
                        stateDuration = Random.Range(1.6f, 3.6f),
                    };
                    idx++;
                }
            }
        }

        private void AttachMesh(GameObject go, Mesh mesh)
        {
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ravenMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
