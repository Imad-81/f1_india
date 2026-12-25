using System.Collections.Generic;
using F1India.Core;
using F1India.Track;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// Zero-GC pooled pedestrian crowd manager for Hyderabad City sidewalks & Woxsen walkways.
    /// Animates 80 stylized low-poly people with procedural walk cycles and GTA-style dive-dodge
    /// safety AI when the F1 car approaches at speed (no Colliders/Rigidbodies/Animators).
    /// </summary>
    public class WoxsenCrowdManager : MonoBehaviour
    {
        public HyderabadCityGenerator CityGen;
        public int CrowdCount = 80;
        public float SpawnRadius = 155f;
        public float DespawnRadius = 185f;

        private struct PedAgent
        {
            public Transform Root;
            public Transform ArmL, ArmR, LegL, LegR;
            public Vector3 WalkDir;
            public float WalkSpeed;
            public float Phase;
            public float SideTimer;
            public float DodgeTimer;
            public Vector3 DodgeDir;
            public bool InHyderabad;
            public bool Active;
        }

        private readonly List<PedAgent> _peds = new();
        private F1CarController _car;
        private Transform _poolRoot;
        private float _toastCooldown;

        private static readonly Vector3[] WoxsenWalkSpots =
        {
            new Vector3(112f, 0.2f, -60f),
            new Vector3(132f, 0.2f, -60f),
            new Vector3(154f, 0.2f, -62f),
            new Vector3(95f, 0.2f, -38f),
            new Vector3(-35f, 0.2f, -340f),
            new Vector3(-18f, 0.2f, -348f),
            new Vector3(-48f, 0.2f, -495f),
            new Vector3(-28f, 0.2f, -502f),
        };

        private static readonly string[] DodgeToasts =
        {
            "AREY BOSS! SIDEWALK PE F1?!",
            "CHAI SPILLED BRO!",
            "HYDERABAD METRO IS SAFER!"
        };

        public int ActivePedestrianCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _peds.Count; i++)
                    if (_peds[i].Active) c++;
                return c;
            }
        }

        public int DodgingCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _peds.Count; i++)
                    if (_peds[i].Active && _peds[i].DodgeTimer > 0f) c++;
                return c;
            }
        }

        private void Start()
        {
            if (CityGen == null) CityGen = FindAnyObjectByType<HyderabadCityGenerator>();
            _poolRoot = new GameObject("Crowd_Pool").transform;
            _poolRoot.SetParent(transform, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material MakeMat(string n, Color c)
            {
                var m = new Material(sh) { name = n, enableInstancing = true };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.22f);
                return m;
            }

            Material[] shirtMats =
            {
                MakeMat("Mat_Ped_White",   WoxsenPalette.GoalWhite),
                MakeMat("Mat_Ped_Coral",   WoxsenPalette.WoxsenCoral),
                MakeMat("Mat_Ped_Blue",    WoxsenPalette.TruckBlue),
                MakeMat("Mat_Ped_Saffron", WoxsenPalette.FlagSaffron),
                MakeMat("Mat_Ped_Green",   WoxsenPalette.SignGreen),
                MakeMat("Mat_Ped_Yellow",  WoxsenPalette.CurbYellow),
            };
            Material pantsMat = MakeMat("Mat_Ped_Pants", WoxsenPalette.SteelCharcoal);
            Material skinMat = MakeMat("Mat_Ped_Skin", WoxsenPalette.VillageOchre);

            for (int i = 0; i < CrowdCount; i++)
            {
                var p = BuildPedestrian($"Ped_{i}", shirtMats[i % shirtMats.Length], pantsMat, skinMat);
                p.Root.SetParent(_poolRoot, false);
                p.Root.gameObject.SetActive(false);
                p.WalkSpeed = Random.Range(1.35f, 2.25f);
                p.Phase = Random.Range(0f, Mathf.PI * 2f);
                p.SideTimer = Random.Range(5f, 12f);
                _peds.Add(p);
            }
        }

        private PedAgent BuildPedestrian(string name, Material shirt, Material pants, Material skin)
        {
            var root = new GameObject(name).transform;
            Transform Box(string n, Vector3 lp, Vector3 ls, Material m, Transform parent)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = n;
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(parent, false);
                g.transform.localPosition = lp;
                g.transform.localScale = ls;
                var mr = g.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return g.transform;
            }

            Box("Head",  new Vector3(0f, 1.56f, 0f), new Vector3(0.28f, 0.28f, 0.28f), skin, root);
            Box("Torso", new Vector3(0f, 1.12f, 0f), new Vector3(0.42f, 0.56f, 0.24f), shirt, root);

            var armLPiv = new GameObject("ArmL").transform; armLPiv.SetParent(root, false); armLPiv.localPosition = new Vector3(-0.27f, 1.36f, 0f);
            Box("Mesh", new Vector3(0f, -0.24f, 0f), new Vector3(0.13f, 0.48f, 0.13f), shirt, armLPiv);
            var armRPiv = new GameObject("ArmR").transform; armRPiv.SetParent(root, false); armRPiv.localPosition = new Vector3( 0.27f, 1.36f, 0f);
            Box("Mesh", new Vector3(0f, -0.24f, 0f), new Vector3(0.13f, 0.48f, 0.13f), shirt, armRPiv);

            var legLPiv = new GameObject("LegL").transform; legLPiv.SetParent(root, false); legLPiv.localPosition = new Vector3(-0.12f, 0.82f, 0f);
            Box("Mesh", new Vector3(0f, -0.40f, 0f), new Vector3(0.15f, 0.80f, 0.16f), pants, legLPiv);
            var legRPiv = new GameObject("LegR").transform; legRPiv.SetParent(root, false); legRPiv.localPosition = new Vector3( 0.12f, 0.82f, 0f);
            Box("Mesh", new Vector3(0f, -0.40f, 0f), new Vector3(0.15f, 0.80f, 0.16f), pants, legRPiv);

            return new PedAgent
            {
                Root = root,
                ArmL = armLPiv,
                ArmR = armRPiv,
                LegL = legLPiv,
                LegR = legRPiv,
                WalkDir = Vector3.forward,
            };
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_toastCooldown > 0f) _toastCooldown -= dt;
            if (_car == null) _car = FindAnyObjectByType<F1CarController>();
            if (_car == null) return;

            Vector3 carPos = _car.transform.position;
            float carSpd = _car.SpeedMs;
            Vector3 carVel = _car.GetComponent<Rigidbody>() != null ? _car.GetComponent<Rigidbody>().linearVelocity : _car.transform.forward * carSpd;
            bool inHyd = CityGen != null && carPos.x > CityGen.CityOrigin.x - 120f;
            float despSq = DespawnRadius * DespawnRadius;

            for (int i = 0; i < _peds.Count; i++)
            {
                var p = _peds[i];
                if (!p.Active || p.InHyderabad != inHyd || (p.Root.position - carPos).sqrMagnitude > despSq)
                {
                    RespawnPed(ref p, carPos, inHyd, i);
                    _peds[i] = p;
                    if (!p.Active) continue;
                }

                Vector3 pos = p.Root.position;
                Vector3 toPed = pos - carPos;
                toPed.y = 0f;
                float d2 = toPed.sqrMagnitude;

                // GTA-style dive-dodge safety AI!
                if (p.DodgeTimer <= 0f && carSpd > 6.5f && d2 < 10.5f * 10.5f)
                {
                    Vector3 flatVel = new Vector3(carVel.x, 0f, carVel.z);
                    if (flatVel.sqrMagnitude > 0.1f)
                    {
                        flatVel.Normalize();
                        Vector3 side = new Vector3(-flatVel.z, 0f, flatVel.x);
                        float sideSign = Mathf.Sign(Vector3.Dot(toPed, side));
                        if (Mathf.Abs(sideSign) < 0.01f) sideSign = 1f;
                        p.DodgeDir = (side * sideSign + flatVel * 0.15f).normalized;
                        p.DodgeTimer = 1.4f;

                        if (_toastCooldown <= 0f && carSpd > 14f)
                        {
                            _toastCooldown = 6.0f;
                            string msg = inHyd
                                ? DodgeToasts[Random.Range(0, DodgeToasts.Length)]
                                : "ATTENDANCE LATE HAI BHAI!";
                            _car.TriggerToast(msg, "CLOSE CALL");
                        }
                    }
                }

                if (p.DodgeTimer > 0f)
                {
                    p.DodgeTimer -= dt;
                    pos += p.DodgeDir * (6.5f * dt);
                    p.Root.position = pos;
                    p.Root.rotation = Quaternion.LookRotation(p.DodgeDir, Vector3.up);
                    // Arms thrown up in panic while sprinting out of the F1 car's path
                    float hop = Mathf.Abs(Mathf.Sin(p.DodgeTimer * 14f)) * 0.25f;
                    p.ArmL.localRotation = Quaternion.Euler(-155f, 0f, -18f);
                    p.ArmR.localRotation = Quaternion.Euler(-155f, 0f,  18f);
                    p.LegL.localRotation = Quaternion.Euler(Mathf.Sin(p.DodgeTimer * 22f) * 38f, 0f, 0f);
                    p.LegR.localRotation = Quaternion.Euler(-Mathf.Sin(p.DodgeTimer * 22f) * 38f, 0f, 0f);
                    pos.y = (inHyd ? CityGen.CityOrigin.y + 0.18f : 0.20f) + hop;
                    p.Root.position = pos;
                }
                else
                {
                    p.SideTimer -= dt;
                    if (p.SideTimer <= 0f)
                    {
                        p.SideTimer = Random.Range(6f, 14f);
                        p.WalkDir = -p.WalkDir;
                    }
                    pos += p.WalkDir * (p.WalkSpeed * dt);
                    p.Root.position = pos;
                    if (p.WalkDir.sqrMagnitude > 0.01f)
                        p.Root.rotation = Quaternion.LookRotation(p.WalkDir, Vector3.up);

                    p.Phase += dt * p.WalkSpeed * 4.5f;
                    float swing = Mathf.Sin(p.Phase) * 28f;
                    p.LegL.localRotation = Quaternion.Euler(swing, 0f, 0f);
                    p.LegR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                    p.ArmL.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 0f);
                    p.ArmR.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 0f);
                }

                _peds[i] = p;
            }
        }

        private void RespawnPed(ref PedAgent p, Vector3 carPos, bool inHyd, int idx)
        {
            p.InHyderabad = inHyd;
            p.DodgeTimer = 0f;

            if (inHyd && CityGen != null)
            {
                float b = CityGen.BlockSize;
                int ccx = Mathf.Max(CityGen.MinChunkX, Mathf.FloorToInt((carPos.x - CityGen.CityOrigin.x) / b));
                int ccz = Mathf.FloorToInt((carPos.z - CityGen.CityOrigin.z) / b);

                for (int attempt = 0; attempt < 16; attempt++)
                {
                    int rx = Mathf.Max(CityGen.MinChunkX, ccx + Random.Range(-1, 2));
                    int rz = ccz + Random.Range(-1, 2);
                    int mask = CityGen.GetCellMask(rx, rz);
                    if (mask == 0) continue;

                    Vector3 center = CityGen.CellCenterWorld(rx, rz);
                    bool ewRoad = (mask & 10) != 0; // E or W road
                    bool nsRoad = (mask & 5) != 0;  // N or S road
                    bool useEW = (ewRoad && nsRoad) ? ((idx + attempt) % 2 == 0) : ewRoad;
                    float side = ((idx + attempt) % 2 == 0) ? 1f : -1f;
                    float along = Random.Range(-b * 0.42f, b * 0.42f);
                    // Strictly off asphalt: road half-width is 12m, sidewalk edge is ±14.8m!
                    Vector3 spawnPos = useEW
                        ? new Vector3(center.x + along, CityGen.CityOrigin.y + 0.18f, center.z + side * 15.2f)
                        : new Vector3(center.x + side * 15.2f, CityGen.CityOrigin.y + 0.18f, center.z + along);

                    if (Vector3.Distance(spawnPos, carPos) > SpawnRadius) continue;

                    p.Root.position = spawnPos;
                    p.WalkDir = useEW ? (Random.value > 0.5f ? Vector3.right : Vector3.left)
                                      : (Random.value > 0.5f ? Vector3.forward : Vector3.back);
                    p.Root.rotation = Quaternion.LookRotation(p.WalkDir, Vector3.up);
                    p.Root.gameObject.SetActive(true);
                    p.Active = true;
                    return;
                }
            }
            else if (!inHyd)
            {
                Vector3 baseSpot = WoxsenWalkSpots[idx % WoxsenWalkSpots.Length];
                Vector3 jitter = new Vector3(Random.Range(-14f, 14f), 0f, Random.Range(-4f, 4f));
                p.Root.position = baseSpot + jitter;
                p.WalkDir = Random.value > 0.5f ? Vector3.right : Vector3.left;
                p.Root.rotation = Quaternion.LookRotation(p.WalkDir, Vector3.up);
                p.Root.gameObject.SetActive(true);
                p.Active = true;
                return;
            }

            p.Root.gameObject.SetActive(false);
            p.Active = false;
        }
    }
}
