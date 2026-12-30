using UnityEngine;
using UnityEngine.Rendering;

namespace DotGalacticos.Melee
{
    // Çevresel infazların suyu, alevi ve kırıkları. Malzemeler Resources/Melee/Finish altındadır.
    public static class FinishEffects
    {
        // Kopan musluktan fışkıran su
        public static ParticleSystem Water(Transform source)
        {
            ParticleSystem system = Create("Water Jet", source, "Water", 500);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.85f, 1.1f);
            main.startSpeedMultiplier = 4.6f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.95f);
            main.gravityModifier = 1f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 300f;
            Cone(system, 11f, 0.012f);
            Stretch(system, 0.03f);
            system.Play();
            return system;
        }

        // Ocağın gözünden taşan alev
        public static ParticleSystem Flame(Transform source)
        {
            ParticleSystem system = Create("Burner Flame", source, "Flame", 160);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.055f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.gravityModifier = -0.15f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 260f;
            Cone(system, 24f, 0.09f);
            Stretch(system, 0.05f);
            Light glow = system.gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.55f, 0.2f);
            glow.range = 2.5f;
            glow.intensity = 6f;
            system.Play();
            return system;
        }

        // Porselen ya da cam kırıkları
        public static void Chips(Vector3 point, Vector3 way, int count)
        {
            if (Physics.Raycast(point - way * 0.05f, way, out RaycastHit hit, 0.4f, 1 << 0 | 1 << 7 | 1 << 8 | 1 << 16, QueryTriggerInteraction.Ignore))
                point = hit.point;
            else
                hit.normal = -way;
            hit.point = point;
            for (int i = 0; i < count; i++)
                CombatEffects.SurfaceDust(hit, way);
        }

        private static ParticleSystem Create(string name, Transform source, string material, int most)
        {
            var holder = new GameObject(name);
            // Kapalıyken eklenmezse sistem ayarlanmadan oynamaya başlıyor
            holder.SetActive(false);
            holder.transform.SetPositionAndRotation(source.position, Quaternion.LookRotation(source.up, -source.forward));
            ParticleSystem system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("Melee/Finish/" + material);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            holder.SetActive(true);
            return system;
        }

        private static void Cone(ParticleSystem system, float angle, float radius)
        {
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
        }

        private static void Stretch(ParticleSystem system, float velocityScale)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = velocityScale;
            renderer.lengthScale = 1f;
        }
    }
}
