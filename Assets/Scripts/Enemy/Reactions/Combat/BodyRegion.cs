namespace Gelibolu.Combat
{
    public enum BodyRegion
    {
        Head, Torso, Pelvis,
        LeftUpperArm, LeftForearm, RightUpperArm, RightForearm,
        LeftThigh, LeftShin, RightThigh, RightShin,
        // Append only: existing prefab/profile enum values must keep their meaning.
        Abdomen, LeftFoot, RightFoot
    }

    public static class BodyRegions
    {
        public const int Count = 14;
        public static bool IsArm(this BodyRegion region) => region >= BodyRegion.LeftUpperArm && region <= BodyRegion.RightForearm;
        public static bool IsLeg(this BodyRegion region) => region >= BodyRegion.LeftThigh && region <= BodyRegion.RightShin || region.IsFoot();
        public static bool IsFoot(this BodyRegion region) => region == BodyRegion.LeftFoot || region == BodyRegion.RightFoot;
        public static bool IsLeftLeg(this BodyRegion region) => region == BodyRegion.LeftThigh || region == BodyRegion.LeftShin || region == BodyRegion.LeftFoot;
        public static bool IsLowerTrunk(this BodyRegion region) => region == BodyRegion.Abdomen || region == BodyRegion.Pelvis;
        public static bool IsTrunk(this BodyRegion region) => region == BodyRegion.Torso || region.IsLowerTrunk();
        public static BodyRegion PhysicalRegion(this BodyRegion region) => region == BodyRegion.Abdomen ? BodyRegion.Torso
            : region == BodyRegion.LeftFoot ? BodyRegion.LeftShin : region == BodyRegion.RightFoot ? BodyRegion.RightShin : region;
    }
}
