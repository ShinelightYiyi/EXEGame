using System;

namespace Neon.Pulse
{
    public enum JourneyContract { None, Parry, Bank }

    public sealed partial class Journey
    {
        // Bits use the same positions as the corresponding charms, but never
        // enter the route mask: earning a module does not change a normal fork.
        int contractMask,contractRewards,parryBefore,parryCount,bankBefore;

        public JourneyContract OfferedContract=>Node!=Node.Route?JourneyContract.None:Sector switch
        {
            0 when Book.rules.startPoints>0=>JourneyContract.Parry,
            1 when CanBank()=>JourneyContract.Bank,
            _=>JourneyContract.None
        };

        bool CanBank()
        {
            if(Fuel>=Book.rules.ultMax)return true;
            if(Book.rules.chargeCap<1)return false;
            foreach(string id in Deck)
            {
                Skill card=Book.Find(id);
                if(card!=null&&card.cost>0&&card.cost<=Book.rules.maxPoints&&card.charge!=ChargeRule.None)return true;
            }
            return false;
        }

        public JourneyContract Contract=>Sector switch
        {
            1 when (contractMask&(int)Charm.Echo)!=0=>JourneyContract.Parry,
            2 when (contractMask&(int)Charm.Adapter)!=0=>JourneyContract.Bank,
            _=>JourneyContract.None
        };

        public static Charm ContractPrize(JourneyContract kind)=>kind switch
        {
            JourneyContract.Parry=>Charm.Echo,
            JourneyContract.Bank=>Charm.Adapter,
            _=>0
        };

        public int EquippedCharms=>Charms|contractRewards;
        public int OpeningPoints=>Math.Max(0,Book.rules.startPoints-(Contract==JourneyContract.Parry?1:0));
        public int ContractGoal=>Contract switch
        {
            JourneyContract.Parry=>2,
            JourneyContract.Bank=>Book.rules.ultMax,
            _=>0
        };

        // In combat the live actor owns progress. Until the battle actually
        // ends, no partial achievement or broken pledge enters a checkpoint.
        public int ContractProgress=>Contract switch
        {
            JourneyContract.Parry=>Math.Min(ContractGoal,Node==Node.Clash?Fight.A.Stats.Perfect:parryCount),
            JourneyContract.Bank=>Node==Node.Clash?Fight.A.Fuel:Fuel,
            _=>0
        };

        public bool ContractWon=>(contractRewards&(int)ContractPrize(Contract))!=0;
        public bool ContractFailed=>Contract!=JourneyContract.None && !ContractWon &&
            (Battles>Sector || (Contract==JourneyContract.Bank && Node==Node.Clash && Fight.A.Stats.Finishes!=0));

        public bool ChooseContract()
        {
            var kind=OfferedContract;
            if(kind==JourneyContract.None)return false;
            contractMask|=(int)ContractPrize(kind);
            if(kind==JourneyContract.Parry)parryBefore=Totals.Perfect;
            else bankBefore=Totals.Finishes;
            Choose(false);
            return true;
        }

        partial void AdjustOpening(ref int points)=>points=OpeningPoints;

        partial void ApplyContracts(Unit hero)
        {
            hero.Sp=OpeningPoints;
            // A replay after settlement must not gain this encounter's prize.
            if(Sector>=2)hero.Charms|=contractRewards&(int)Charm.Echo;
            if(Sector>=3)hero.Charms|=contractRewards&(int)Charm.Adapter;
        }

        partial void SettleContract(bool won)
        {
            if(Contract==JourneyContract.Parry)
            {
                parryCount=Fight.A.Stats.Perfect;
                if(won && parryCount>=ContractGoal)contractRewards|=(int)Charm.Echo;
            }
            else if(Contract==JourneyContract.Bank && won && Fight.A.Stats.Finishes==0 && Fuel==ContractGoal)
                contractRewards|=(int)Charm.Adapter;
        }
    }
}
