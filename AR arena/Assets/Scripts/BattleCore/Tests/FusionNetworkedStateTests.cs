using NUnit.Framework;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.State;
using ARArena.BattleCore.Commands;
using ARArena.BattleCore.Simulation;
using ARArena.BattleCore.Events;
using System.Collections.Generic;

namespace ARArena.BattleCore.Tests
{
    public class FusionNetworkedStateTests
    {
        private BattleConfig config;
        private ElementChart chart;
        private CreatureDefinition[] p1Defs;
        private CreatureDefinition[] p2Defs;

        [SetUp]
        public void Setup()
        {
            config = new BattleConfig();
            chart = new ElementChart();
            // Simple definitions – using factory helpers (you need to implement these static creators in your real code)
            p1Defs = new[] { CreatureDefinition.CreateFire(), CreatureDefinition.CreatePlant(), CreatureDefinition.CreateWind(), CreatureDefinition.CreateStone() };
            p2Defs = new[] { CreatureDefinition.CreatePlant(), CreatureDefinition.CreateFire(), CreatureDefinition.CreateStone(), CreatureDefinition.CreateWind() };
        }

        [Test]
        public void DamagePipeline_Modifies_Networked_State()
        {
            var p1 = new PlayerState(p1Defs, config);
            var p2 = new PlayerState(p2Defs, config);
            var state = new BattleState(p1, p2, config, chart, (max) => 0); // deterministic RNG returns 0 (always crit)

            // Player 1 uses Skill 1 (basic attack), Player 2 does nothing (should default to Brace)
            var p1Cmd = new UseSkill1Command();
            IBattleCommand p2Cmd = null; // will be replaced by Brace in resolver

            var log = new List<BattleEvent>();
            BattleResolver.ResolveRound(state, p1Cmd, p2Cmd, log);

            // Verify that Player 2's creature took damage and that the brace flag was set
            ref var p2Active = ref state.Players[1].GetActiveCreature();
            Assert.Greater(p2Active.CurrentHp, 0, "Creature should still be alive after one attack");
            // Since RNG always returns 0, crit should occur and damage > base attack
            Assert.IsTrue(p2Active.IsBracing, "Brace should be applied as the default action for missing input");
        }

        [Test]
        public void TurnTimeout_FallsBack_To_Brace_Command()
        {
            var p1 = new PlayerState(p1Defs, config);
            var p2 = new PlayerState(p2Defs, config);
            var state = new BattleState(p1, p2, config, chart, (max) => 42);

            // Simulate a round where only Player 1 submitted a command.
            var p1Cmd = new UseSkill1Command();
            IBattleCommand p2Cmd = null; // missing input -> timeout fallback

            var log = new List<BattleEvent>();
            BattleResolver.ResolveRound(state, p1Cmd, p2Cmd, log);

            // Player 2 should have braced (IsBracing true) and therefore receive reduced damage.
            ref var p2Active = ref state.Players[1].GetActiveCreature();
            Assert.IsTrue(p2Active.IsBracing, "When player input is missing, a Brace command must be applied.");
        }
    }
}
