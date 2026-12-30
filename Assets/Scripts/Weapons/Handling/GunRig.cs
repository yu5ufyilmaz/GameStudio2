using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Guns
{
    // Silah modelinin hareketli parçaları. Modeldeki nesneler adlarından bulunur ve parçanın boş bir
    // üst nesnesine toplanır; animasyon o nesneyi oynatır. Bulunamayan parça sadece oynamaz.
    public sealed class GunRig
    {
        private sealed class Part
        {
            public string[] Names;
            public Vector3 Pivot;
            public GunPart Parent = GunPart.Gun;
            public Transform Node;
        }

        private const int IgnoreRaycastLayer = 2;
        private const float DroppedLifetime = 12f;

        // Silah modellerinin namlusu kendi -Z yönüne bakar; tutuşlar ise namlu +Z yazılır.
        public static readonly Quaternion ModelFacing = Quaternion.Euler(0f, 180f, 0f);

        // Altıncı yuvanın karşısındaki fişek (ShellNames'teki sırası)
        private const int OppositeShell = 2;

        // Karşılıklı iki yuvanın arası (metre)
        private const float ShellDistance = 0.0806f;

        // Pompalının modeldeki beş fişeği, ateş sırasıyla
        private static readonly string[] ShellNames =
        {
            "Cercle.015", "Cercle.014", "Cercle.012", "Cercle.011", "Cercle.013",
        };

        // Pompalının sadece doldururken görünen yedek fişeği
        public const string SpareShell = "Cercle.006";

        private readonly Transform model;
        private readonly float unit;
        private readonly Dictionary<GunPart, Part> parts;
        private readonly Dictionary<GunPart, Placement> places = new Dictionary<GunPart, Placement>();

        public Transform[] Shells { get; } = new Transform[0];

        public GunRig(GunType type, Transform model)
        {
            this.model = model;
            // Kök uzayının bir birimi kaç metre
            unit = model.lossyScale.x;
            parts = Describe(type);

            foreach (KeyValuePair<GunPart, Part> pair in parts)
            {
                Part part = pair.Value;
                var children = new List<Transform>();
                foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
                    if (Array.IndexOf(part.Names, child.name) >= 0)
                        children.Add(child);
                if (children.Count == 0)
                {
                    Debug.LogWarning($"{model.name}: {pair.Key} parçası modelde yok, oynatılmayacak.");
                    continue;
                }

                part.Node = new GameObject(pair.Key.ToString()).transform;
                part.Node.SetParent(model, false);
                foreach (Transform child in children)
                    child.SetParent(part.Node, true);
            }

            if (type == GunType.Shotgun && Has(GunPart.Cylinder))
            {
                var shells = new List<Transform>();
                foreach (string shell in ShellNames)
                    foreach (Transform child in parts[GunPart.Cylinder].Node)
                        if (child.name == shell)
                            shells.Add(child);
                // Modelde altı yuva ama beş fişek var; altıncısı, tam karşıdaki fişeğin eşi
                if (shells.Count == ShellNames.Length)
                    shells.Add(CopyAcross(shells[OppositeShell]));
                Shells = shells.ToArray();
                Show(GunPart.Shell, false);
            }
        }

        private Transform CopyAcross(Transform shell)
        {
            Transform copy = UnityEngine.Object.Instantiate(shell.gameObject, shell.parent).transform;
            copy.name = "Cercle.016";
            copy.localPosition = shell.localPosition + Vector3.right * (ShellDistance / unit);
            return copy;
        }

        private static Dictionary<GunPart, Part> Describe(GunType type)
        {
            var found = new Dictionary<GunPart, Part>();
            switch (type)
            {
                case GunType.Rifle:
                    found[GunPart.Magazine] = New(new Vector3(0.004f, -0.07f, 0.025f), "Magazine");
                    found[GunPart.Bolt] = New(new Vector3(0.02f, 0.088f, -0.104f), "Bolt");
                    break;
                case GunType.Pistol:
                    found[GunPart.Magazine] = New(new Vector3(0f, 0.05f, 0.03f), "Magazine");
                    found[GunPart.Crank] = New(new Vector3(-0.03f, 0.112f, 0.228f), "Crank");
                    break;
                case GunType.M1911:
                    found[GunPart.Magazine] = New(
                        new Vector3(0f, 0.055f, -0.02f), "magazine_low.001", "follower_low.001");
                    found[GunPart.Slide] = New(
                        Vector3.zero, "slide_low.001", "sight rear_low.001", "sight_front_low.001",
                        "extractor_low.001", "firing_pin_stop_low.001", "pin_firing_low.001");
                    break;
                case GunType.G18:
                    found[GunPart.Magazine] = New(new Vector3(0f, 0.02f, -0.033f), "Magazine");
                    found[GunPart.Slide] = New(Vector3.zero, "Slide");
                    break;
                case GunType.Shotgun:
                    var axis = new Vector3(0.0395f, 0.005f, 0.02f);
                    found[GunPart.Crane] = New(axis, "Cercle.005");
                    found[GunPart.Cylinder] = New(
                        axis, "Cercle", "Cercle.011", "Cercle.012", "Cercle.013", "Cercle.014", "Cercle.015");
                    found[GunPart.Cylinder].Parent = GunPart.Crane;
                    found[GunPart.Ejector] = New(axis, "Cylindre.001");
                    found[GunPart.Ejector].Parent = GunPart.Crane;
                    found[GunPart.Shell] = New(new Vector3(-0.0395f, -0.019f, 0.02f), SpareShell);
                    break;
            }
            return found;
        }

        private static Part New(Vector3 pivot, params string[] names) => new Part { Pivot = pivot, Names = names };

        public bool Has(GunPart part) => parts.TryGetValue(part, out Part found) && found.Node != null;

        public Vector3 PivotOf(GunPart part) => parts.TryGetValue(part, out Part found) ? found.Pivot : Vector3.zero;

        public GunPart ParentOf(GunPart part) => parts.TryGetValue(part, out Part found) ? found.Parent : GunPart.Gun;

        public IEnumerable<GunPart> All => parts.Keys;

        // Parçanın silah uzayındaki yeri; elin tuttuğu parçayla gitmesi için okunur
        public Placement PlaceOf(GunPart part) => places.TryGetValue(part, out Placement place) ? place : Placement.Identity;

        public void Place(GunPart part, Placement place)
        {
            places[part] = place;
            if (!Has(part))
                return;
            Transform node = parts[part].Node;
            node.localPosition = ModelFacing * place.Position / unit;
            node.localRotation = ModelFacing * place.Rotation * Quaternion.Inverse(ModelFacing);
        }

        public void Show(GunPart part, bool isShown)
        {
            if (Has(part))
                parts[part].Node.gameObject.SetActive(isShown);
        }

        // Parçanın bir kopyası silahtan ayrılır ve yere düşer
        public void Drop(GunPart part, Vector3 velocity, Vector3 spin, CharacterController owner)
        {
            if (Has(part))
                Drop(parts[part].Node, velocity, spin, owner, 0.25f);
        }

        public static void Drop(Transform source, Vector3 velocity, Vector3 spin, CharacterController owner, float mass)
        {
            GameObject dropped = UnityEngine.Object.Instantiate(source.gameObject, source.position, source.rotation);
            dropped.name = source.name + " (düşen)";
            dropped.transform.localScale = source.lossyScale;
            dropped.SetActive(true);

            foreach (MeshFilter mesh in dropped.GetComponentsInChildren<MeshFilter>())
            {
                mesh.gameObject.layer = IgnoreRaycastLayer;
                BoxCollider box = mesh.gameObject.AddComponent<BoxCollider>();
                box.center = mesh.sharedMesh.bounds.center;
                box.size = mesh.sharedMesh.bounds.size;
                if (owner != null)
                    Physics.IgnoreCollision(box, owner);
            }

            Rigidbody body = dropped.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity + (owner != null ? owner.velocity : Vector3.zero);
            body.angularVelocity = spin;
            dropped.AddComponent<Sound.DropSound>().Sound = mass < 0.06f ? "Prop.Casing" : "Prop.MagazineDrop";
            UnityEngine.Object.Destroy(dropped, DroppedLifetime);
        }
    }
}
