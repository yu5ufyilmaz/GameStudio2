using UnityEngine;

namespace DotGalacticos.Guns
{
    // Bir elin silah ya da silahın bir parçası üzerindeki duruşu.
    public sealed class HandGrip
    {
        // Bilek, silahın kendi uzayında: metre, x sağ, y yukarı, z namlu yönü
        public readonly Vector3 Position;

        // Elin T-pozdan (avuç yere bakar) dönüşü
        public readonly Quaternion Rotation;

        // 15 boğum: başparmak, işaret, orta, yüzük, serçe (derece, T-pozda)
        public readonly Vector3[] Fingers;

        // Tetikten uzakta, gövdenin yanında düz duran işaret parmağı; sadece kabzayı tutan elde
        public readonly Vector3[] RestingIndex;

        public HandGrip(Vector3 position, Quaternion rotation, Vector3[] fingers, Vector3[] restingIndex = null)
        {
            Position = position;
            Rotation = rotation;
            Fingers = fingers;
            RestingIndex = restingIndex;
        }
    }

    // Tutuşlar eldivenin modeli silahın modeline değecek şekilde hesaplandı, elle yazılmadı:
    // avuç ve parmak içleri yüzeye yaslanır, hiçbir yerinden içeri girmez.
    public static class GunGrips
    {
        // Tüfeğin kabzası
        public static readonly HandGrip RifleGrip = new HandGrip(
            new Vector3(0.0245f, -0.0394f, -0.1895f),
            new Quaternion(0.50392f, 0.53992f, 0.40861f, -0.53628f),
            new[]
            {
                new Vector3(64.1f, 31.2f, 19.7f), new Vector3(0f, -0.8f, 0.5f), new Vector3(0f, 41.5f, -24.9f),
                new Vector3(0f, 14f, 6.5f), new Vector3(0f, 0f, -23.3f), new Vector3(0f, 0f, -68.4f),
                new Vector3(0f, 8f, -45.7f), new Vector3(0f, 0f, -108f), new Vector3(0f, 0f, -6.6f),
                new Vector3(0f, 6f, -76.2f), new Vector3(0f, 0f, -77.5f), new Vector3(0f, 0f, -8.1f),
                new Vector3(0f, 4.4f, -83.8f), new Vector3(0f, 0f, -53.2f), new Vector3(0f, 0f, -12.5f),
            },
            new[] { new Vector3(0f, -6.1f, -1.3f), new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -51.4f) }
        );

        // Tüfeğin ahşap el kundağı
        public static readonly HandGrip RifleHandguard = new HandGrip(
            new Vector3(-0.0425f, -0.0936f, 0.1401f),
            new Quaternion(-0.30823f, 0.0182f, 0.94851f, 0.07058f),
            new[]
            {
                new Vector3(3.4f, -16.7f, -0.7f), new Vector3(0f, -31.3f, 18.8f), new Vector3(0f, -27.9f, 16.7f),
                new Vector3(0f, -10.8f, 46f), new Vector3(0f, 0f, 42.7f), new Vector3(0f, 0f, 27.5f),
                new Vector3(0f, -12.4f, 72.8f), new Vector3(0f, 0f, 26.2f), new Vector3(0f, 0f, 9.1f),
                new Vector3(0f, -6.5f, 72.8f), new Vector3(0f, 0f, 40.1f), new Vector3(0f, 0f, 41.3f),
                new Vector3(0f, -10.5f, 91.9f), new Vector3(0f, 0f, 42f), new Vector3(0f, 0f, 10.3f),
            }
        );

        // Tüfeğin şarjörü
        public static readonly HandGrip RifleMagazine = new HandGrip(
            new Vector3(-0.0607f, -0.1009f, -0.023f),
            new Quaternion(-0.37279f, 0.59825f, 0.60193f, 0.37523f),
            new[]
            {
                new Vector3(23.1f, -61.1f, -16f), new Vector3(0f, -7.1f, 4.3f), new Vector3(0f, -33f, 19.8f),
                new Vector3(0f, -8.2f, 72f), new Vector3(0f, 0f, 72.8f), new Vector3(0f, 0f, 25.5f),
                new Vector3(0f, -10.3f, 69.7f), new Vector3(0f, 0f, 72.1f), new Vector3(0f, 0f, 36f),
                new Vector3(0f, -7.4f, 67.6f), new Vector3(0f, 0f, 71.4f), new Vector3(0f, 0f, 22.8f),
                new Vector3(0f, -0.4f, 51.8f), new Vector3(0f, 0f, 61.5f), new Vector3(0f, 0f, 48.9f),
            }
        );

        // Tüfeğin kurma topuzu, üstten uzanarak
        public static readonly HandGrip RifleBolt = new HandGrip(
            new Vector3(-0.1099f, 0.1769f, -0.1076f),
            new Quaternion(0.0361f, 0.93369f, 0.18332f, 0.30546f),
            new[]
            {
                new Vector3(20f, -10f, 0f), new Vector3(0f, -10f, 6f), new Vector3(0f, -10f, 6f),
                new Vector3(0f, -8f, 41.7f), new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, 1.2f),
                new Vector3(0f, 1f, 75.1f), new Vector3(0f, 0f, 87.7f), new Vector3(0f, 0f, 47.8f),
                new Vector3(0f, -1.3f, 66.9f), new Vector3(0f, 0f, 81f), new Vector3(0f, 0f, 47.7f),
                new Vector3(0f, -2f, 65.8f), new Vector3(0f, 0f, 80.2f), new Vector3(0f, 0f, 47.7f),
            }
        );

        // Tabancanın kabzası
        public static readonly HandGrip PistolGrip = new HandGrip(
            new Vector3(0.017f, 0.0484f, -0.0755f),
            new Quaternion(-0.49256f, -0.34129f, -0.50883f, 0.61806f),
            new[]
            {
                new Vector3(62.4f, -27.3f, -40.5f), new Vector3(0f, -8.1f, 4.8f), new Vector3(0f, -19.9f, 11.9f),
                new Vector3(0f, -14f, -10.8f), new Vector3(0f, 0f, -51.7f), new Vector3(0f, 0f, -3.3f),
                new Vector3(0f, 0.8f, -54.3f), new Vector3(0f, 0f, -57.9f), new Vector3(0f, 0f, -59.6f),
                new Vector3(0f, -8.8f, -61.2f), new Vector3(0f, 0f, -51.2f), new Vector3(0f, 0f, -62.1f),
                new Vector3(0f, 13.8f, -54.4f), new Vector3(0f, 0f, -69.3f), new Vector3(0f, 0f, -19.8f),
            },
            new[] { new Vector3(0f, -22f, 3.5f), new Vector3(0f, 0f, -55.1f), new Vector3(0f, 0f, -19f) }
        );

        // Sağ elin üstünden, başparmak ileride
        public static readonly HandGrip PistolSupport = new HandGrip(
            new Vector3(-0.0684f, 0.0375f, -0.026f),
            new Quaternion(-0.3045f, 0.45691f, 0.72308f, 0.41912f),
            new[]
            {
                new Vector3(-20.3f, -0.1f, 5.6f), new Vector3(0f, -1f, 0.6f), new Vector3(0f, -3f, 1.8f),
                new Vector3(0f, -4.7f, 42.4f), new Vector3(0f, 0f, 44.3f), new Vector3(0f, 0f, 28.6f),
                new Vector3(0f, -6.3f, 45.5f), new Vector3(0f, 0f, 59.4f), new Vector3(0f, 0f, 37.4f),
                new Vector3(0f, -4.5f, 46.9f), new Vector3(0f, 0f, 58.8f), new Vector3(0f, 0f, 34.5f),
                new Vector3(0f, -3.4f, 49.9f), new Vector3(0f, 0f, 59.4f), new Vector3(0f, 0f, 36.1f),
            }
        );

        // Şarjörün altı avuçta, işaret parmağı önünde
        public static readonly HandGrip PistolMagazine = new HandGrip(
            new Vector3(0.0034f, -0.0966f, -0.0123f),
            new Quaternion(0.70392f, -0.47997f, -0.51681f, 0.0839f),
            new[]
            {
                new Vector3(34f, -9.1f, -7.1f), new Vector3(0f, -8.5f, 5.1f), new Vector3(0f, -21.6f, 13f),
                new Vector3(0f, -14f, -11.3f), new Vector3(0f, 0f, 58.9f), new Vector3(0f, 0f, 61.6f),
                new Vector3(0f, -10.7f, 31.6f), new Vector3(0f, 0f, 94.4f), new Vector3(0f, 0f, 57.9f),
                new Vector3(0f, 7.4f, 26.5f), new Vector3(0f, 0f, 94.1f), new Vector3(0f, 0f, 62.3f),
                new Vector3(0f, 5f, 27f), new Vector3(0f, 0f, 94.2f), new Vector3(0f, 0f, 53.1f),
            }
        );

        // Avuçla şarjörü yerine iten el
        public static readonly HandGrip PistolPush = new HandGrip(
            new Vector3(0.0052f, -0.0553f, 0.0048f),
            new Quaternion(-0.44678f, 0.16401f, 0.79751f, -0.37076f),
            new[]
            {
                new Vector3(-20f, -65.4f, -37.8f), new Vector3(0f, -3f, 1.8f), new Vector3(0f, -5f, 3f),
                new Vector3(0f, 1.6f, 10.4f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 1.9f, 10.5f), new Vector3(0f, 0f, 8.8f), new Vector3(0f, 0f, 6.5f),
                new Vector3(0f, 1.4f, 10.6f), new Vector3(0f, 0f, 8.7f), new Vector3(0f, 0f, 5.2f),
                new Vector3(0f, 1.1f, 10.8f), new Vector3(0f, 0f, 8.7f), new Vector3(0f, 0f, 5.2f),
            }
        );

        // Soldaki kurma kolu
        public static readonly HandGrip PistolCrank = new HandGrip(
            new Vector3(-0.1115f, -0.0067f, 0.0682f),
            new Quaternion(-0.51418f, 0.60322f, 0.57106f, 0.21364f),
            new[]
            {
                new Vector3(35.1f, -7.9f, 9.7f), new Vector3(0f, -7.1f, 4.3f), new Vector3(0f, -25.6f, 15.4f),
                new Vector3(0f, -10.1f, -1.2f), new Vector3(0f, 0f, 62.1f), new Vector3(0f, 0f, 45.8f),
                new Vector3(0f, -0.8f, 14f), new Vector3(0f, 0f, 67.8f), new Vector3(0f, 0f, 57.5f),
                new Vector3(0f, -0.7f, 14.9f), new Vector3(0f, 0f, 65.4f), new Vector3(0f, 0f, 35.6f),
                new Vector3(0f, -0.6f, 15.4f), new Vector3(0f, 0f, 64.2f), new Vector3(0f, 0f, 35.2f),
            }
        );

        // M1911 kabzası
        public static readonly HandGrip M1911Grip = new HandGrip(
            new Vector3(-0.0009f, 0.0441f, -0.1224f),
            new Quaternion(0.58096f, 0.35717f, 0.45971f, -0.56884f),
            new[]
            {
                new Vector3(28.6f, 7.6f, -30.2f), new Vector3(0f, -15f, 9f), new Vector3(0f, -18.8f, 11.3f),
                new Vector3(0f, -0.8f, -9.4f), new Vector3(0f, 0f, -45.1f), new Vector3(0f, 0f, -51.9f),
                new Vector3(0f, 1.1f, -37.8f), new Vector3(0f, 0f, -77.8f), new Vector3(0f, 0f, -51.7f),
                new Vector3(0f, -7.9f, -40.7f), new Vector3(0f, 0f, -80.3f), new Vector3(0f, 0f, -47.5f),
                new Vector3(0f, -14f, -36.7f), new Vector3(0f, 0f, -77.5f), new Vector3(0f, 0f, -33.7f),
            },
            new[] { new Vector3(0f, -10.5f, 0.7f), new Vector3(0f, 0f, -43.2f), new Vector3(0f, 0f, -41f) }
        );

        // Sağ elin üstünden, başparmak ileride
        public static readonly HandGrip M1911Support = new HandGrip(
            new Vector3(-0.0756f, 0.0591f, -0.0638f),
            new Quaternion(-0.30295f, 0.54822f, 0.65796f, 0.41805f),
            new[]
            {
                new Vector3(0.7f, -5.6f, -8.8f), new Vector3(0f, -5.7f, 3.4f), new Vector3(0f, -9f, 5.4f),
                new Vector3(0f, -11.6f, 10f), new Vector3(0f, 0f, 66.5f), new Vector3(0f, 0f, 39.5f),
                new Vector3(0f, -13.8f, 41.9f), new Vector3(0f, 0f, 55.7f), new Vector3(0f, 0f, 32.7f),
                new Vector3(0f, -10.1f, 41.8f), new Vector3(0f, 0f, 54f), new Vector3(0f, 0f, 30.1f),
                new Vector3(0f, -8.1f, 43f), new Vector3(0f, 0f, 54f), new Vector3(0f, 0f, 33.6f),
            }
        );

        // Şarjörün altı avuçta, işaret parmağı önünde
        public static readonly HandGrip M1911Magazine = new HandGrip(
            new Vector3(-0.0271f, -0.0443f, -0.0459f),
            new Quaternion(0.5883f, -0.58494f, -0.55821f, 0.01249f),
            new[]
            {
                new Vector3(8.9f, -21.2f, -16.5f), new Vector3(0f, -48.3f, 29f), new Vector3(0f, -67.9f, 40.7f),
                new Vector3(0f, -14f, -6f), new Vector3(0f, 0f, 108f), new Vector3(0f, 0f, 71.1f),
                new Vector3(0f, -7.7f, 80.2f), new Vector3(0f, 0f, 90.5f), new Vector3(0f, 0f, 50.6f),
                new Vector3(0f, -3.9f, 78.5f), new Vector3(0f, 0f, 90f), new Vector3(0f, 0f, 56.7f),
                new Vector3(0f, -3f, 77.8f), new Vector3(0f, 0f, 89.2f), new Vector3(0f, 0f, 50.7f),
            }
        );

        // Avuçla şarjörü yerine iten el
        public static readonly HandGrip M1911Push = new HandGrip(
            new Vector3(0.0044f, -0.0347f, -0.0281f),
            new Quaternion(-0.41562f, 0.14878f, 0.81104f, -0.38385f),
            new[]
            {
                new Vector3(63.4f, -9.5f, -19.5f), new Vector3(0f, -5f, 3f), new Vector3(0f, -5f, 3f),
                new Vector3(0f, 0.3f, 14.5f), new Vector3(0f, 0f, 10.8f), new Vector3(0f, 0f, 6.4f),
                new Vector3(0f, 0.1f, 13.8f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 0f, 13.8f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 0f, 13.8f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
            }
        );

        // Sürgüyü üstten kavrayan el
        public static readonly HandGrip M1911Slide = new HandGrip(
            new Vector3(-0.0877f, 0.1558f, -0.0369f),
            new Quaternion(-0.04933f, 0.97531f, -0.02164f, 0.21418f),
            new[]
            {
                new Vector3(10.9f, -30.9f, 3.7f), new Vector3(0f, -54.5f, 32.7f), new Vector3(0f, -65.1f, 39f),
                new Vector3(0f, -12.6f, 30.6f), new Vector3(0f, 0f, 81.6f), new Vector3(0f, 0f, 39f),
                new Vector3(0f, -6f, 35.2f), new Vector3(0f, 0f, 72.8f), new Vector3(0f, 0f, 51.8f),
                new Vector3(0f, -0.6f, 44.2f), new Vector3(0f, 0f, 76.1f), new Vector3(0f, 0f, 20f),
                new Vector3(0f, -0.5f, 38.1f), new Vector3(0f, 0f, 78.3f), new Vector3(0f, 0f, 28f),
            }
        );

        // G18 kabzası
        public static readonly HandGrip G18Grip = new HandGrip(
            new Vector3(0.0149f, 0.052f, -0.1175f),
            new Quaternion(-0.52309f, -0.41389f, -0.39826f, 0.62965f),
            new[]
            {
                new Vector3(50.1f, -15.7f, -35.5f), new Vector3(0f, -14.8f, 8.9f), new Vector3(0f, -20f, 12f),
                new Vector3(0f, 3.6f, -23.7f), new Vector3(0f, 0f, -20.6f), new Vector3(0f, 0f, -62.7f),
                new Vector3(0f, 7.7f, -50.8f), new Vector3(0f, 0f, -47.9f), new Vector3(0f, 0f, -51.7f),
                new Vector3(0f, -7.9f, -61.8f), new Vector3(0f, 0f, -39.1f), new Vector3(0f, 0f, -52f),
                new Vector3(0f, -14f, -55.8f), new Vector3(0f, 0f, -32.2f), new Vector3(0f, 0f, -24.7f),
            },
            new[] { new Vector3(0f, -6.8f, 5.5f), new Vector3(0f, 0f, -55.1f), new Vector3(0f, 0f, -24.7f) }
        );

        // Sağ elin üstünden, başparmak ileride
        public static readonly HandGrip G18Support = new HandGrip(
            new Vector3(-0.0635f, 0.0459f, -0.0703f),
            new Quaternion(-0.33816f, 0.47377f, 0.68443f, 0.43903f),
            new[]
            {
                new Vector3(1.4f, 2.7f, -3.1f), new Vector3(0f, -9.8f, 5.9f), new Vector3(0f, 17.9f, -10.8f),
                new Vector3(0f, -7.2f, 33.3f), new Vector3(0f, 0f, 57.5f), new Vector3(0f, 0f, 35.7f),
                new Vector3(0f, -7.2f, 49.9f), new Vector3(0f, 0f, 57f), new Vector3(0f, 0f, 37.5f),
                new Vector3(0f, -4.2f, 55.5f), new Vector3(0f, 0f, 57.8f), new Vector3(0f, 0f, 35.1f),
                new Vector3(0f, -2.1f, 60.8f), new Vector3(0f, 0f, 58.7f), new Vector3(0f, 0f, 34.5f),
            }
        );

        // Uzun şarjörün altı avuçta, işaret parmağı önünde
        public static readonly HandGrip G18Magazine = new HandGrip(
            new Vector3(0.0053f, -0.1266f, -0.0728f),
            new Quaternion(-0.60761f, 0.33023f, 0.66483f, -0.28241f),
            new[]
            {
                new Vector3(62.8f, -18f, -4.4f), new Vector3(0f, 14.8f, -8.9f), new Vector3(0f, -36.1f, 21.6f),
                new Vector3(0f, -14f, -14.8f), new Vector3(0f, 0f, 68.5f), new Vector3(0f, 0f, 34.8f),
                new Vector3(0f, 14f, 22.2f), new Vector3(0f, 0f, 105.9f), new Vector3(0f, 0f, 39f),
                new Vector3(0f, 2f, 23f), new Vector3(0f, 0f, 103.2f), new Vector3(0f, 0f, 59.8f),
                new Vector3(0f, 1.1f, 23.2f), new Vector3(0f, 0f, 102f), new Vector3(0f, 0f, 56.9f),
            }
        );

        // Avuçla şarjörü yerine iten el
        public static readonly HandGrip G18Push = new HandGrip(
            new Vector3(0.0057f, -0.0886f, -0.0513f),
            new Quaternion(-0.45129f, 0.15228f, 0.79152f, -0.38294f),
            new[]
            {
                new Vector3(60.5f, 8.5f, -49.6f), new Vector3(0f, -5f, 3f), new Vector3(0f, -5f, 3f),
                new Vector3(0f, 0.1f, 11.6f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 0.1f, 7.6f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 0.1f, 7.7f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, 0f, 7.7f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
            }
        );

        // Sürgüyü üstten kavrayan el
        public static readonly HandGrip G18Slide = new HandGrip(
            new Vector3(-0.0745f, 0.1729f, -0.0671f),
            new Quaternion(0.10312f, 0.95079f, -0.10262f, 0.27357f),
            new[]
            {
                new Vector3(21.5f, -16.7f, -10f), new Vector3(0f, -55f, 33f), new Vector3(0f, -45.6f, 27.4f),
                new Vector3(0f, -10.5f, 13.9f), new Vector3(0f, 0f, 95.3f), new Vector3(0f, 0f, 45.3f),
                new Vector3(0f, -3.5f, 26.8f), new Vector3(0f, 0f, 76.2f), new Vector3(0f, 0f, 75f),
                new Vector3(0f, -10.2f, 51.5f), new Vector3(0f, 0f, 88.6f), new Vector3(0f, 0f, 54.2f),
                new Vector3(0f, -6.8f, 36.5f), new Vector3(0f, 0f, 83.4f), new Vector3(0f, 0f, 63f),
            }
        );

        // Pompalının dipçik boynu
        public static readonly HandGrip ShotgunGrip = new HandGrip(
            new Vector3(0.0475f, 0.0123f, -0.2499f),
            new Quaternion(-0.38711f, -0.24775f, -0.56568f, 0.68467f),
            new[]
            {
                new Vector3(54.4f, -8.8f, -22.5f), new Vector3(0f, -14.9f, 8.9f), new Vector3(0f, -19.6f, 11.8f),
                new Vector3(0f, 2.1f, 2.2f), new Vector3(0f, 0f, -73.1f), new Vector3(0f, 0f, -41.8f),
                new Vector3(0f, -1.6f, -36.3f), new Vector3(0f, 0f, -74f), new Vector3(0f, 0f, -54.4f),
                new Vector3(0f, 0.7f, -62.8f), new Vector3(0f, 0f, -79.5f), new Vector3(0f, 0f, -54.3f),
                new Vector3(0f, 0.8f, -84.7f), new Vector3(0f, 0f, -79.7f), new Vector3(0f, 0f, -40.2f),
            },
            new[] { new Vector3(0f, -18.9f, 25f), new Vector3(0f, 0f, -43.9f), new Vector3(0f, 0f, -60f) }
        );

        // Namluların altı
        public static readonly HandGrip ShotgunForearm = new HandGrip(
            new Vector3(-0.0137f, -0.016f, 0.1605f),
            new Quaternion(-0.26522f, 0.06883f, 0.95802f, 0.08435f),
            new[]
            {
                new Vector3(69f, 27.8f, -46.4f), new Vector3(0f, -51.6f, 31f), new Vector3(0f, 2.3f, -1.4f),
                new Vector3(0f, -3.5f, 42.8f), new Vector3(0f, 0f, 53f), new Vector3(0f, 0f, 9.4f),
                new Vector3(0f, -7.6f, 72.4f), new Vector3(0f, 0f, 17.1f), new Vector3(0f, 0f, 39.8f),
                new Vector3(0f, -14f, 77.3f), new Vector3(0f, 0f, 18.1f), new Vector3(0f, 0f, 24f),
                new Vector3(0f, -11.3f, 81.6f), new Vector3(0f, 0f, 12.6f), new Vector3(0f, 0f, 2f),
            }
        );

        // Tamburu alttan tutan el
        public static readonly HandGrip ShotgunCylinder = new HandGrip(
            new Vector3(-0.0147f, -0.0813f, 0.0044f),
            new Quaternion(-0.30945f, 0.10916f, 0.94367f, 0.04268f),
            new[]
            {
                new Vector3(55.7f, 27f, -2.2f), new Vector3(0f, -29.7f, 17.8f), new Vector3(0f, -19.2f, 11.5f),
                new Vector3(0f, -6.7f, 63.5f), new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 2.1f),
                new Vector3(0f, -10f, 58.2f), new Vector3(0f, 0f, 19.5f), new Vector3(0f, 0f, 14.4f),
                new Vector3(0f, -4.7f, 58f), new Vector3(0f, 0f, 15.6f), new Vector3(0f, 0f, 9.7f),
                new Vector3(0f, -2f, 65f), new Vector3(0f, 0f, 20.3f), new Vector3(0f, 0f, 21.1f),
            }
        );

        // Tamburun önündeki kovan iticiye basan avuç
        public static readonly HandGrip ShotgunEjector = new HandGrip(
            new Vector3(0.019f, -0.0428f, 0.116f),
            new Quaternion(-0.48111f, 0.56226f, 0.58972f, -0.32347f),
            new[]
            {
                new Vector3(-20.7f, -64.9f, -59.8f), new Vector3(0f, -11.6f, 7f), new Vector3(0f, -5f, 3f),
                new Vector3(0f, -0.4f, 48.6f), new Vector3(0f, 0f, 9.6f), new Vector3(0f, 0f, 5.7f),
                new Vector3(0f, -0.4f, 47.8f), new Vector3(0f, 0f, 10.7f), new Vector3(0f, 0f, 6.3f),
                new Vector3(0f, -0.4f, 47.9f), new Vector3(0f, 0f, 10.7f), new Vector3(0f, 0f, 6.7f),
                new Vector3(0f, -0.4f, 48f), new Vector3(0f, 0f, 10.7f), new Vector3(0f, 0f, 6.3f),
            }
        );

        // İki parmak ve başparmak arasında fişek
        public static readonly HandGrip ShotgunShell = new HandGrip(
            new Vector3(-0.1098f, -0.104f, -0.0583f),
            new Quaternion(-0.56162f, 0.66429f, 0.4176f, 0.26249f),
            new[]
            {
                new Vector3(48.4f, -12.9f, -12.9f), new Vector3(0f, -2.4f, 1.4f), new Vector3(0f, -35.6f, 21.4f),
                new Vector3(0f, -9.5f, 13.4f), new Vector3(0f, 0f, 58f), new Vector3(0f, 0f, 35.5f),
                new Vector3(0f, -1.6f, 22.4f), new Vector3(0f, 0f, 66.1f), new Vector3(0f, 0f, 47.1f),
                new Vector3(0f, -1.2f, 23.3f), new Vector3(0f, 0f, 65.2f), new Vector3(0f, 0f, 37.2f),
                new Vector3(0f, -1f, 23.8f), new Vector3(0f, 0f, 64.8f), new Vector3(0f, 0f, 36.9f),
            }
        );

        // Kar98 dipçik boynu
        public static readonly HandGrip Kar98Grip = new HandGrip(
            new Vector3(0.0068f, 0.008f, -0.0755f),
            new Quaternion(-0.40662f, -0.34058f, -0.47919f, 0.69931f),
            new[]
            {
                new Vector3(16.3f, 22.4f, -17.8f), new Vector3(0f, -15f, 9f), new Vector3(0f, 75f, -45f),
                new Vector3(0f, -4.6f, -22.8f), new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, -8.9f),
                new Vector3(0f, 0.2f, -38.6f), new Vector3(0f, 0f, -65.6f), new Vector3(0f, 0f, -51f),
                new Vector3(0f, -2.8f, -56.1f), new Vector3(0f, 0f, -71.8f), new Vector3(0f, 0f, -41.7f),
                new Vector3(0f, -4.8f, -61.9f), new Vector3(0f, 0f, -72.3f), new Vector3(0f, 0f, -39.3f),
            },
            new[] { new Vector3(0f, -12.5f, 10.5f), new Vector3(0f, 0f, -38.7f), new Vector3(0f, 0f, -35.4f) }
        );

        // Kar98 ön kundağı
        public static readonly HandGrip Kar98Forend = new HandGrip(
            new Vector3(-0.0609f, -0.0248f, 0.3392f),
            new Quaternion(-0.33378f, 0.3043f, 0.88779f, 0.08839f),
            new[]
            {
                new Vector3(33.1f, -13.5f, -39f), new Vector3(0f, -55f, 33f), new Vector3(0f, -75f, 45f),
                new Vector3(0f, -14f, 5.5f), new Vector3(0f, 0f, 101f), new Vector3(0f, 0f, 35.1f),
                new Vector3(0f, -14f, 41.1f), new Vector3(0f, 0f, 91.4f), new Vector3(0f, 0f, 25.6f),
                new Vector3(0f, -6.9f, 66.7f), new Vector3(0f, 0f, 67.5f), new Vector3(0f, 0f, 6.1f),
                new Vector3(0f, -14f, 92f), new Vector3(0f, 0f, 53.8f), new Vector3(0f, 0f, 17.9f),
            }
        );
    }
}
