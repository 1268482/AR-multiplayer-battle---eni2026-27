using System;

namespace ARArena.BattleCore.Data
{
    public class CreatureDefinition
    {
        public string Id { get; set; }
        public ElementType Element { get; set; }
        public int BaseAtk { get; set; }
        public int BaseHp { get; set; }
        public int BaseSpeed { get; set; }
        public StatusType SignatureStatus { get; set; }

        public CreatureDefinition(string id, ElementType element, int baseAtk, int baseHp, int baseSpeed, StatusType signatureStatus)
        {
            Id = id;
            Element = element;
            BaseAtk = baseAtk;
            BaseHp = baseHp;
            BaseSpeed = baseSpeed;
            SignatureStatus = signatureStatus;
        }

        public static CreatureDefinition CreateFire()
        {
            return new CreatureDefinition("Fire", ElementType.Fire, 7, 30, 3, StatusType.Burn);
        }

        public static CreatureDefinition CreatePlant()
        {
            return new CreatureDefinition("Plant", ElementType.Plant, 6, 25, 4, StatusType.Petrify);
        }

        public static CreatureDefinition CreateWind()
        {
            return new CreatureDefinition("Wind", ElementType.Wind, 4, 40, 5, StatusType.Poise);
        }

        public static CreatureDefinition CreateStone()
        {
            return new CreatureDefinition("Stone", ElementType.Stone, 4, 40, 2, StatusType.Barrier);
        }
    }

    public class StatusDefinition
    {
        public StatusType Id { get; set; }
        public int Magnitude { get; set; }
        public int MaxStacks { get; set; }
        public bool ResetsOnHolderDeath { get; set; }

        public StatusDefinition(StatusType id, int magnitude, int maxStacks, bool resetsOnHolderDeath = true)
        {
            Id = id;
            Magnitude = magnitude;
            MaxStacks = maxStacks;
            ResetsOnHolderDeath = resetsOnHolderDeath;
        }
    }

    public class ElementChart
    {
        private readonly float[,] m_Multipliers = new float[4, 4];

        public ElementChart()
        {
            // Initialize defaults to 1.0 (no arbitrary type advantages)
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    m_Multipliers[i, j] = 1.0f;
                }
            }
        }

        public void SetMultiplier(ElementType attacker, ElementType defender, float mult)
        {
            m_Multipliers[(int)attacker, (int)defender] = mult;
        }

        public float GetMultiplier(ElementType attacker, ElementType defender)
        {
            return m_Multipliers[(int)attacker, (int)defender];
        }
    }

    public class BattleConfig
    {
        public int StartMagic { get; set; } = 10;
        public int MaxMagic { get; set; } = 60;
        public int Skill1Gain { get; set; } = 10;
        public int Skill3Cost { get; set; } = 20;
        public float Skill3PowerMult { get; set; } = 1.25f;
        public int DeathRefund { get; set; } = 10;
        public float BaseCrit { get; set; } = 0.10f;
        public float CritMult { get; set; } = 2.0f;
        public float HpPerEvolve { get; set; } = 0.5f;
        public float AtkPerEvolve { get; set; } = 1.0f;
        public float BraceReduction { get; set; } = 0.5f;
        public float TurnTimerSeconds { get; set; } = 6.0f;
        public float MatchTimerSeconds { get; set; } = 60.0f;
    }
}
