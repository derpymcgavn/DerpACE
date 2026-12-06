using ACE.Server.WorldObjects;
using ACE.Server.WorldObjects.Entity;

namespace ACE.Server.Network.GameMessages.Messages
{
    public class GameMessagePrivateUpdateSkill : GameMessage
    {
        public GameMessagePrivateUpdateSkill(WorldObject worldObject, CreatureSkill creatureSkill)
            : base(GameMessageOpcode.PrivateUpdateSkill, GameMessageGroup.UIQueue, 37)
        {
            Writer.Write(worldObject.Sequences.GetNextSequence(Sequence.SequenceType.UpdateSkill, creatureSkill.Skill));

            // Retail Skill::UnPack uses high-word 1 to preserve InitLevel, skipping legacy XP conversion.
            ushort adjustPP = 1;

            Writer.Write((uint)creatureSkill.Skill);
            Writer.Write(creatureSkill.Ranks);
            Writer.Write(adjustPP);
            Writer.Write((uint)creatureSkill.AdvancementClass);
            Writer.Write(creatureSkill.ExperienceSpent);

            Writer.Write(worldObject is Player player ? player.GetClientSkillInitLevel(creatureSkill) : creatureSkill.InitLevel);
            Writer.Write(creatureSkill.PropertiesSkill.ResistanceAtLastCheck);
            Writer.Write(creatureSkill.PropertiesSkill.LastUsedTime);
        }
    }
}
