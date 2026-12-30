using System.Collections.Generic;
using DotGalacticos.Guns.Demo;
using UnityEngine;

// Kayıt noktasında olanlar. Sahne yeniden yüklenince kaybolmaz; oyun kapanınca, bölüm bitince silinir.
public class LevelProgress
{
    public static LevelProgress Last;

    public string Scene;
    public Vector3 Position;
    public float Yaw;
    public int Health;
    public float Seconds;
    public int Kills;
    public PlayerGunSelector.KeptGun[] Guns;

    // Adlarıyla: biten olaylar, ölen adı olan düşmanlar, yerden alınanlar
    public readonly HashSet<string> Events = new HashSet<string>();
    public readonly HashSet<string> Named = new HashSet<string>();
    public readonly HashSet<string> Taken = new HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        Last = null;
    }
}
