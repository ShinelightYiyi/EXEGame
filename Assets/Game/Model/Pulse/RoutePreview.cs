using System;

namespace Neon.Pulse
{
    // Next battle health with and without one more paid workshop repair.
    // Only the route's free heal is added. Neither branch spends any money.
    public readonly struct RoutePreview
    {
        public readonly int WithoutRepair,WithRepair;
        public int Gain=>WithRepair-WithoutRepair;
        public RoutePreview(Journey trip,bool danger)
        {
            int heal=danger?0:trip.Settings.normalHeal;
            WithoutRepair=After(trip.Life,heal,trip.Max);
            WithRepair=After(After(trip.Life,trip.Settings.repairHp,trip.Max),heal,trip.Max);
        }
        internal static int After(int life,int heal,int max)=>life+Math.Min(max-life,Math.Max(0,heal));
    }
}
