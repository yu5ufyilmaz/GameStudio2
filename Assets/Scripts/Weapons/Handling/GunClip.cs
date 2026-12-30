using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Guns
{
    // Yer ve dönüş. Silahın uzayı: metre, x sağ, y yukarı, z namlu yönü.
    public struct Placement
    {
        public Vector3 Position;
        public Quaternion Rotation;

        public Placement(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        public static Placement Identity => new Placement(Vector3.zero, Quaternion.identity);

        public static Placement operator *(Placement a, Placement b) =>
            new Placement(a.Position + a.Rotation * b.Position, a.Rotation * b.Rotation);

        public Vector3 Apply(Vector3 point) => Position + Rotation * point;

        public Placement Inverse
        {
            get
            {
                Quaternion back = Quaternion.Inverse(Rotation);
                return new Placement(back * -Position, back);
            }
        }

        // Verilen nokta etrafında dönüş, sonra kayma
        public static Placement Around(Vector3 pivot, Vector3 offset, Vector3 angles)
        {
            Quaternion rotation = Quaternion.Euler(angles);
            return new Placement(pivot + offset - rotation * pivot, rotation);
        }

        public static Placement Blend(Placement a, Placement b, float t) =>
            new Placement(Vector3.Lerp(a.Position, b.Position, t), Quaternion.Slerp(a.Rotation, b.Rotation, t));
    }

    public enum GunPart
    {
        // Silahın kendisi ve oyuncunun gövdesi (silah oynasa da yerinde kalan nokta)
        Gun,
        Body,

        Magazine,
        Slide,
        Bolt,
        Crank,
        Crane,
        Cylinder,
        Ejector,
        Shell,
    }

    public enum GunMoment
    {
        // Dolu şarjör yerine oturdu ya da fişek girdi; mermi bu anda sayılır
        Loaded,

        // Boş şarjör yere düşer
        DropMagazine,

        // Boş kovanlar tamburdan dökülür
        EjectCases,

        // Kurma tamamlandı: kilitli sürgü artık kendi yerinde
        Released,

        // Tambur sıradaki boş yuvayı ele çevirir / ateşe hazır yuvayı namluya getirir
        TurnToEmpty,
        TurnToLoaded,

        ShowShell,
        HideShell,

        // Tek elle doldururken: şarjör düştü, yenisi kemerde
        HideMagazine,
        ShowMagazine,
    }

    // Silahın, sol elin ve hareketli parçaların zaman içindeki yeri. Her izde anahtarlar arasında hız
    // süreklidir: durulan anahtarda hız sıfırdır, "through" olanın üstünden durmadan geçilir.
    public sealed class GunClip
    {
        public struct Key
        {
            public float Time;
            public GunPart On;
            public Vector3 Offset;
            public Vector3 Angles;
            public HandGrip Grip;
            public bool Through;
        }

        public struct Cue
        {
            public float Time;
            public GunMoment Moment;
            public string Sound;
            public float Volume;
            public Vector3 Nudge;
            public bool IsMoment;
        }

        public float Duration { get; }

        public readonly List<Key> Gun = new List<Key>();
        public readonly List<Key> Hand = new List<Key>();
        public readonly Dictionary<GunPart, List<Key>> Parts = new Dictionary<GunPart, List<Key>>();
        public readonly List<Cue> Cues = new List<Cue>();

        public GunClip(float duration)
        {
            Duration = duration;
        }

        #region Yazım

        // Silahın normal duruşundan kayması (metre) ve eğimi (derece: x namlu aşağı, y sağa, z sola yatık)
        public GunClip Hold(float time, float x, float y, float z, float pitch, float yaw, float roll, bool through = false)
        {
            Gun.Add(new Key
            {
                Time = time,
                Offset = new Vector3(x, y, z),
                Angles = new Vector3(pitch, yaw, roll),
                Through = through,
            });
            return this;
        }

        public GunClip Left(float time, HandGrip grip, GunPart on = GunPart.Gun)
        {
            Hand.Add(new Key { Time = time, Grip = grip, On = on });
            return this;
        }

        public GunClip Left(
            float time, HandGrip grip, GunPart on, float x, float y, float z,
            float pitch = 0f, float yaw = 0f, float roll = 0f, bool through = false)
        {
            Hand.Add(new Key
            {
                Time = time,
                Grip = grip,
                On = on,
                Offset = new Vector3(x, y, z),
                Angles = new Vector3(pitch, yaw, roll),
                Through = through,
            });
            return this;
        }

        public GunClip Move(
            GunPart part, float time, GunPart on, float x, float y, float z,
            float pitch = 0f, float yaw = 0f, float roll = 0f, bool through = false)
        {
            if (!Parts.TryGetValue(part, out List<Key> keys))
                Parts[part] = keys = new List<Key>();
            keys.Add(new Key
            {
                Time = time,
                On = on,
                Offset = new Vector3(x, y, z),
                Angles = new Vector3(pitch, yaw, roll),
                Through = through,
            });
            return this;
        }

        public GunClip At(float time, GunMoment moment)
        {
            Cues.Add(new Cue { Time = time, Moment = moment, IsMoment = true });
            return this;
        }

        public GunClip Sound(float time, string name, float volume = 1f)
        {
            Cues.Add(new Cue { Time = time, Sound = name, Volume = volume });
            return this;
        }

        // Kameraya küçük bir sarsıntı (derece)
        public GunClip Nudge(float time, float pitch, float yaw, float roll)
        {
            Cues.Add(new Cue { Time = time, Nudge = new Vector3(pitch, yaw, roll) });
            return this;
        }

        #endregion

        // time anındaki yer. place bir anahtarın o andaki yerini verir; hareketli bir parçaya bağlı
        // anahtarlar parçayla birlikte taşınır. İki komşu anahtar arasındaki geçiş oranını da döndürür.
        public static Placement Sample(
            List<Key> keys, float time, Func<Key, Placement> place, out Key from, out Key to, out float blend)
        {
            int next = 0;
            while (next < keys.Count && keys[next].Time <= time)
                next++;

            if (next == 0 || next == keys.Count)
            {
                from = to = keys[next == 0 ? 0 : next - 1];
                blend = 0f;
                return place(from);
            }

            from = keys[next - 1];
            to = keys[next];
            Placement start = place(from);
            Placement end = place(to);
            float span = to.Time - from.Time;
            float t = (time - from.Time) / span;

            Vector3 startSpeed = Vector3.zero;
            Vector3 endSpeed = Vector3.zero;
            if (from.Through && next >= 2)
                startSpeed = (end.Position - place(keys[next - 2]).Position) / (to.Time - keys[next - 2].Time);
            if (to.Through && next + 1 < keys.Count)
                endSpeed = (place(keys[next + 1]).Position - start.Position) / (keys[next + 1].Time - from.Time);

            float t2 = t * t;
            float t3 = t2 * t;
            blend = (t3 - 2f * t2 + t) * (from.Through ? 1f : 0f)
                + (3f * t2 - 2f * t3)
                + (t3 - t2) * (to.Through ? 1f : 0f);
            Vector3 position = start.Position * (2f * t3 - 3f * t2 + 1f)
                + startSpeed * ((t3 - 2f * t2 + t) * span)
                + end.Position * (3f * t2 - 2f * t3)
                + endSpeed * ((t3 - t2) * span);
            return new Placement(position, Quaternion.Slerp(start.Rotation, end.Rotation, blend));
        }
    }
}
