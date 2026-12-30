using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos
{
    // Kameranın önündeki kolların modeli: deri eldivenler ve paltonun kolları.
    // Asıl karakterin derisi kol kaldırılınca omuzdan yırtılıyordu; bu model yalnız kollardan oluşur,
    // omuzda kapanır ve T-pozdaki iskelete göre ağırlıklandırıldığı için bükülürken ezilmez.
    // Modeli Blender'da değiştirmek için Resources/FirstPerson/FirstPersonArms.fbx; kemik adları aynı kalmalı.
    public static class FirstPersonArms
    {
        private const string Folder = "FirstPerson/";
        private const string Prefix = "CC_Base_";

        // Karakterin iskeletinde avuç gerçek bir elden 4 cm uzun, ön kol o kadar kısa. Görünen kolda
        // bilek öne gelir; parmaklar ve silah yerinde kalır.
        public const float WristShift = 0.042f;
        private const float ThumbShift = 0.028f;

        private static readonly string[] Fingers = { "Index1", "Mid1", "Ring1", "Pinky1" };

        // bones: T-pozda duran kopya iskelet
        public static bool Build(Transform parent, Dictionary<string, Transform> bones, SkinnedMeshRenderer settings)
        {
            var model = Resources.Load<GameObject>(Folder + "FirstPersonArms");
            SkinnedMeshRenderer source = model != null ? model.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (source == null || source.sharedMesh == null)
            {
                Debug.LogError("Resources/FirstPerson/FirstPersonArms yüklenemedi; eski kollar çizilecek.");
                return false;
            }

            Mesh mesh = UnityEngine.Object.Instantiate(source.sharedMesh);
            Transform[] sourceBones = source.bones;
            Matrix4x4[] bindposes = mesh.bindposes;

            // Modelin ekseni ve ölçeği içe aktarma ayarına göre değişebilir; iki omuz ile başparmak
            // iskelettekilerin üstüne getirilerek bulunur.
            Matrix4x4 meshToModel = Frame(name => Array.Find(sourceBones, b => b.name == name).position).inverse
                * sourceBones[0].localToWorldMatrix * bindposes[0];
            Matrix4x4 meshToView = Frame(name => bones[name].position) * meshToModel;

            Transform[] targets = Array.ConvertAll(sourceBones, bone => bones[bone.name]);
            for (int i = 0; i < targets.Length; i++)
                bindposes[i] = targets[i].worldToLocalMatrix * meshToView;
            mesh.bindposes = bindposes;

            var arms = new GameObject("Arms").AddComponent<SkinnedMeshRenderer>();
            arms.transform.SetParent(parent, false);
            arms.gameObject.layer = settings.gameObject.layer;
            arms.sharedMesh = mesh;
            arms.bones = targets;
            Material glove = Resources.Load<Material>(Folder + "ChaGlove");
            Material sleeve = Resources.Load<Material>(Folder + "CoatSleeve");
            arms.sharedMaterials = Array.ConvertAll(
                source.sharedMaterials,
                slot => slot != null && slot.name.StartsWith("Coat") ? sleeve : glove
            );
            arms.renderingLayerMask = settings.renderingLayerMask;
            arms.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            arms.updateWhenOffscreen = true;
            return true;
        }

        public static void ShapeHands(Dictionary<string, Transform> bones)
        {
            foreach (string side in new[] { Prefix + "L_", Prefix + "R_" })
            {
                Transform hand = bones[side + "Hand"];
                Vector3 forward = (hand.position - bones[side + "Forearm"].position).normalized;
                hand.position += forward * WristShift;
                foreach (string finger in Fingers)
                    bones[side + finger].position -= forward * WristShift;
                bones[side + "Thumb1"].position -= forward * ThumbShift;
            }
            Transform gun = bones["GunSpawnPoint"];
            Transform right = bones[Prefix + "R_Hand"];
            gun.position -= (right.position - bones[Prefix + "R_Forearm"].position).normalized * WristShift;
        }

        private static Matrix4x4 Frame(Func<string, Vector3> point)
        {
            Vector3 left = point(Prefix + "L_Upperarm");
            Vector3 across = point(Prefix + "R_Upperarm") - left;
            Vector3 thumb = point(Prefix + "R_Thumb3") - left;
            return Matrix4x4.TRS(left, Quaternion.LookRotation(across, thumb), Vector3.one * across.magnitude);
        }
    }
}
