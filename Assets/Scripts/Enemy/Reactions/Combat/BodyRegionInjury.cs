namespace Gelibolu.Combat
{
    /// <summary>A read-only snapshot; changing this value cannot mutate the actor.</summary>
    public readonly struct BodyRegionInjury
    {
        public readonly BodyRegion Region;
        public readonly float Health, MaximumHealth, BleedRate, BleedTimeRemaining;
        public readonly int WoundCount;
        public float Impairment => MaximumHealth > 0f ? 1f - Health / MaximumHealth : 0f;

        public BodyRegionInjury(BodyRegion region, float health, float maximumHealth,
            float bleedRate, float bleedTimeRemaining, int woundCount)
        {
            Region = region;
            Health = health;
            MaximumHealth = maximumHealth;
            BleedRate = bleedRate;
            BleedTimeRemaining = bleedTimeRemaining;
            WoundCount = woundCount;
        }
    }
}
