using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşmanı tutarken ve infazda oyuncunun kolları onun bedeninin içine girmez. Bütün duruşlar yerleştikten sonra
    // çalışır: avuç yüzeyde durur, dirsek dışarıda kalır, parmaklar değene kadar kapanır.
    [DefaultExecutionOrder(600)]
    [DisallowMultipleComponent]
    public class HandContact : MonoBehaviour
    {
        // Eldivenin yarı kalınlığı ve kolun yarıçapı (metre)
        private const float PalmThick = 0.02f;
        private const float WristThick = 0.028f;
        private const float FingerThick = 0.0095f;
        private const float ElbowThick = 0.05f;
        private const float ShoulderThick = 0.055f;

        // Bu kadar yakındaki avuç tutuyor sayılır, parmaklar kapanır
        private const float GripRange = 0.03f;

        private const float FadeIn = 0.05f;
        private const float FadeOut = 0.2f;

        // Avuç yüzeye yatmak için en çok bu kadar döner (derece)
        private const float MostTilt = 55f;

        // Tutan parmak en çok bu kadar kapanır (1 yumruk)
        private const float MostClose = 0.6f;

        private const int FingerCount = 5;
        private const int FingerSteps = 8;

        // Dirseğin gezindiği açı (derece)
        private const float SwivelStep = 9f;
        private const int SwivelSteps = 9;

        private sealed class Arm
        {
            public Transform Upper;
            public Transform Fore;
            public Transform Hand;
            public Transform[] Knuckles; // İşaret, orta, serçe
            public Transform Thumb;
            public Vector3 Push;
            public Quaternion Tilt = Quaternion.identity;
            public float Swivel;
            public readonly float[] Close = new float[FingerCount];
        }

        private FirstPersonView view;
        private PlayerMelee melee;
        private readonly Arm[] arms = new Arm[2]; // 0 sağ, 1 sol
        private readonly Quaternion[] before = new Quaternion[3];
        private readonly Vector3[] palm = new Vector3[8]; // Eklemler, avuç ortaları, başparmağın eklemi ve ucu
        private readonly Vector3[] tips = new Vector3[12];
        private BodyShape shape;
        private float weight;

        public void Initialize(FirstPersonView owner, PlayerMelee fists)
        {
            view = owner;
            melee = fists;
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "R" : "L";
                arms[i] = new Arm
                {
                    Upper = view.Limb(side + "_Upperarm"),
                    Fore = view.Limb(side + "_Forearm"),
                    Hand = view.Limb(side + "_Hand"),
                    Knuckles = new[] { view.Limb(side + "_Index1"), view.Limb(side + "_Mid1"), view.Limb(side + "_Pinky1") },
                    Thumb = view.Limb(side + "_Thumb2"),
                };
            }
        }

        private void LateUpdate()
        {
            if (view == null)
                return;
            BodyShape touched = melee.TouchedBody;
            if (touched != null && touched != shape)
            {
                shape = touched;
                Rest();
            }
            weight = Mathf.MoveTowards(weight, touched != null ? 1f : 0f, Time.deltaTime / (touched != null ? FadeIn : FadeOut));
            if (weight <= 0f || shape == null || view.FreeHand(false) <= 0f)
            {
                Rest();
                return;
            }
            shape.Measure();
            float share = Mathf.SmoothStep(0f, 1f, weight);
            for (int i = 0; i < 2; i++)
            {
                // Silah tutan el yerinden oynamaz
                float free = share * view.FreeHand(i == 0);
                if (free <= 0f)
                {
                    Rest(arms[i]);
                    continue;
                }
                PlaceArm(i, arms[i], free);
                PlaceFingers(i, arms[i], free);
            }
        }

        private void Rest()
        {
            foreach (Arm arm in arms)
                Rest(arm);
        }

        private static void Rest(Arm arm)
        {
            arm.Push = Vector3.zero;
            arm.Tilt = Quaternion.identity;
            arm.Swivel = 0f;
            System.Array.Clear(arm.Close, 0, FingerCount);
        }

        #region Avuç ve dirsek

        private void PlaceArm(int side, Arm arm, float share)
        {
            Vector3 shoulder = arm.Upper.position;
            Vector3 elbow = arm.Fore.position;
            Vector3 wrist = arm.Hand.position;
            Quaternion hand = arm.Hand.rotation;

            // Bir önceki karedeki itmeden başlar ve yavaşça geri çekilir; el kafanın bir yanından öbürüne sıçramaz
            ReadHand(side, arm, wrist);
            float ease = Mathf.Exp(-9f * Time.deltaTime);
            Vector3 push = arm.Push * ease;
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, arm.Tilt, ease);
            for (int pass = 0; pass < 12; pass++)
            {
                // Dümdüz parmaklar da içerideyse avuç yüzeye yatar
                float worst = 0.0005f;
                Vector3 lever = Vector3.zero;
                Vector3 turnTo = Vector3.zero;
                for (int i = 0; i < tips.Length; i++)
                {
                    Vector3 from = tilt * tips[i];
                    float depth = FingerThick - shape.Distance(wrist + push + from, false, out Vector3 away);
                    if (depth <= worst)
                        continue;
                    worst = depth;
                    lever = from;
                    turnTo = from + away * depth;
                }
                if (worst > 0.001f)
                    tilt = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(lever, turnTo) * tilt, MostTilt);

                Vector3 most = Vector3.zero;
                Deepest(wrist + push, WristThick, ref most);
                for (int i = 0; i < palm.Length; i++)
                    Deepest(wrist + push + tilt * palm[i], i >= palm.Length - 2 ? FingerThick + 0.003f : PalmThick, ref most);
                // Ön kolun ele yakın yarısı da bileği iter
                Deepest(Vector3.Lerp(elbow, wrist + push, 0.75f), WristThick + 0.008f, ref most);
                push += most;
                if (most.sqrMagnitude < 1e-6f && worst <= 0.001f)
                    break;
            }
            arm.Push = push = Vector3.ClampMagnitude(push, 0.2f);
            arm.Tilt = tilt;
            hand = Quaternion.Slerp(Quaternion.identity, tilt, share) * hand;

            float upper = Vector3.Distance(shoulder, elbow);
            float lower = Vector3.Distance(elbow, wrist);
            Vector3 way = wrist + push * share - shoulder;
            float reach = Mathf.Clamp(way.magnitude, Mathf.Abs(upper - lower) + 0.02f, (upper + lower) * 0.998f);
            way = way.normalized;
            Vector3 goal = shoulder + way * reach;
            float along = (upper * upper + reach * reach - lower * lower) / (2f * reach);
            float height = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, way);
            if (bend.sqrMagnitude < 1e-6f)
                bend = Vector3.ProjectOnPlane(Vector3.down, way);
            bend = bend.normalized;

            // Dirsek, kolun en az battığı yöne döner
            float best = float.MaxValue;
            float angle = 0f;
            for (int step = -SwivelSteps; step <= SwivelSteps; step++)
            {
                float turn = step * SwivelStep;
                Vector3 tried = shoulder + way * along + Quaternion.AngleAxis(turn, way) * bend * height;
                float cost = 0f;
                Sink(tried, ElbowThick, ref cost);
                Sink(Vector3.Lerp(tried, goal, 0.3f), ElbowThick - 0.004f, ref cost);
                Sink(Vector3.Lerp(tried, goal, 0.6f), WristThick + 0.012f, ref cost);
                Sink(Vector3.Lerp(shoulder, tried, 0.75f), ShoulderThick, ref cost);
                Sink(Vector3.Lerp(shoulder, tried, 0.5f), ShoulderThick, ref cost);
                float moved = (turn - arm.Swivel) * 0.01f;
                cost += turn * turn * 2e-8f + moved * moved * 1e-4f;
                if (cost >= best)
                    continue;
                best = cost;
                angle = turn;
            }
            arm.Swivel = Mathf.Lerp(arm.Swivel, angle, 1f - Mathf.Exp(-16f * Time.deltaTime));
            elbow = shoulder + way * along + Quaternion.AngleAxis(arm.Swivel * share, way) * bend * height;

            arm.Upper.rotation = Quaternion.FromToRotation(arm.Fore.position - shoulder, elbow - shoulder) * arm.Upper.rotation;
            arm.Fore.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Fore.position, goal - arm.Fore.position) * arm.Fore.rotation;
            arm.Hand.rotation = hand;
        }

        // Avucun ve açık parmakların bileğe göre yerleri
        private void ReadHand(int side, Arm arm, Vector3 wrist)
        {
            for (int i = 0; i < 3; i++)
            {
                palm[i * 2] = arm.Knuckles[i].position - wrist;
                palm[i * 2 + 1] = palm[i * 2] * 0.5f;
            }
            palm[6] = arm.Thumb.position - wrist;
            for (int finger = 0; finger < FingerCount; finger++)
            {
                int first = (side * FingerCount + finger) * 3;
                Keep(first);
                Bend(first, -1f);
                Vector3 middle = view.FingerJoints[first + 1].position;
                Vector3 last = view.FingerJoints[first + 2].position;
                if (finger == 0)
                {
                    palm[7] = last + (last - middle) * 0.7f - wrist;
                    Bend(first, 0f);
                    continue;
                }
                int at = (finger - 1) * 3;
                tips[at] = middle - wrist;
                tips[at + 1] = last - wrist;
                tips[at + 2] = last + (last - middle) * 0.8f - wrist;
                Bend(first, 0f);
            }
        }

        // Nokta yüzeye thick'ten yakınsa, şimdiye kadarki en büyük itmenin üstüne yalnız eksik kalanı ekler
        private void Deepest(Vector3 point, float thick, ref Vector3 most)
        {
            float depth = thick - shape.Distance(point, false, out Vector3 away);
            float already = Vector3.Dot(most, away);
            if (depth > already)
                most += away * (depth - already);
        }

        private void Sink(Vector3 point, float thick, ref float cost)
        {
            float depth = thick - shape.Distance(point, true, out _);
            if (depth > 0f)
                cost += depth * depth;
        }

        #endregion

        #region Parmaklar

        // Her parmak ayrı kapanır: içeri girmişse açılır, avuç değiyorsa yüzeye varana kadar bükülür
        private void PlaceFingers(int side, Arm arm, float share)
        {
            float near = shape.Distance(arm.Knuckles[1].position, false, out _) - PalmThick;
            float most = MostClose * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.4f * GripRange, 1.6f * GripRange, near));
            for (int finger = 0; finger < FingerCount; finger++)
            {
                int first = (side * FingerCount + finger) * 3;
                Keep(first);

                float found = -1f;
                float step = (most + 1f) / FingerSteps;
                for (int i = 0; i <= FingerSteps; i++)
                {
                    float close = most - step * i;
                    if (!IsClear(first, close))
                        continue;
                    found = close;
                    // Basamaklar arasında titremesin diye değdiği açıya kadar inceltilir
                    float inside = close + step;
                    for (int half = 0; i > 0 && half < 4; half++)
                    {
                        float middle = (found + inside) * 0.5f;
                        if (IsClear(first, middle))
                            found = middle;
                        else
                            inside = middle;
                    }
                    break;
                }
                // Yan yana parmaklar birbirinden kopmaz
                if (finger > 1)
                    found = Mathf.Min(found, arm.Close[finger - 1] + 0.3f);
                // Açılmak gecikmez, kapanmak yumuşaktır
                float speed = found < arm.Close[finger] ? 45f : 12f;
                arm.Close[finger] = Mathf.Lerp(arm.Close[finger], found, 1f - Mathf.Exp(-speed * Time.deltaTime));
                Bend(first, arm.Close[finger] * share);
            }
        }

        private void Keep(int first)
        {
            for (int k = 0; k < 3; k++)
                before[k] = view.FingerJoints[first + k].localRotation;
        }

        private bool IsClear(int first, float close)
        {
            Bend(first, close);
            return Clearance(first) >= -0.002f;
        }

        // close: 1 yumruk, 0 geldiği gibi, -1 dümdüz
        private void Bend(int first, float close)
        {
            Quaternion[] goal = close > 0f ? view.FistHand : view.OpenHand;
            float t = Mathf.Abs(close);
            for (int k = 0; k < 3; k++)
                view.FingerJoints[first + k].localRotation = Quaternion.Slerp(before[k], goal[first + k], t);
        }

        private float Clearance(int first)
        {
            Vector3 middle = view.FingerJoints[first + 1].position;
            Vector3 last = view.FingerJoints[first + 2].position;
            Vector3 tip = last + (last - middle) * 0.8f;
            float clear = shape.Distance(tip, false, out _);
            clear = Mathf.Min(clear, shape.Distance(last, false, out _));
            clear = Mathf.Min(clear, shape.Distance((middle + last) * 0.5f, false, out _));
            return clear - FingerThick;
        }

        #endregion
    }
}
