using System;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private float CurbApproach(Driver car,Lane lane,float desired)
        {
            if (car.Character?.Style==DrivingStyle.Indecisive) return desired;
            car.Indicator=0;
            float distance=lane.Length-car.Along;
            int style=unchecked((int)((uint)(car.Id*2654435761L + responseSeed*31L)%100));
            if(!float.IsPositiveInfinity(car.ParkingLimit))
            {
                if(car.ParkingLimit-car.Along<(style<30 ? 8 : 35))car.Indicator=1;
                return desired;
            }
            if(distance>60 || car.Next<0 || lane.Freeway || lane.Class==RoadClass.Ramp)return desired;
            lane.At(lane.Length,out var before);
            Network.Lanes[car.Next].At(0,out var after);
            float dot=Vector3.Dot(before,after);
            if(dot>.82f)return desired;
            bool cautious=car.Character?.Style==DrivingStyle.Cautious;
            if(cautious || style>=10 && distance<(style<36 ? 7 : 44))
                car.Indicator=Vector3.Cross(before,after).Y>0 ? 1 : -1;
            if(!Network.IsSingleFile(lane))return desired;
            // A lower desired corner speed leaves braking and gap decisions to the driver.
            float corner=(cautious ? 2.8f : 3.6f+2*car.Desired)*Math.Clamp(1+.32f*dot,.65f,1.2f);
            return Math.Min(desired,MathF.Sqrt(corner*corner+3.6f*Math.Max(0,distance-4)));
        }

        internal ParkingVisit CurbEncounter(int lane,float along)
        {
            if(lane<0 || lane>=Network.Lanes.Length || !Network.IsSingleFile(Network.Lanes[lane]))return null;
            foreach(var v in movingVisits)
                if(v.Site.Kind==FacilityKind.Parallel && v.Phase==VisitPhase.Entering &&
                    v.Site.Approach.Id==lane && v.Site.EntryAlong>along+5 && v.Site.EntryAlong<along+80 &&
                    v.Cursor<=1 && v.Pause==0)return v;
            return null;
        }
    }

    public sealed partial class RoadNetwork
    {
        private bool[] singleFile;
        internal void BindOneWay(City city)
        {
            singleFile=new bool[Lanes.Length];
            foreach(var lane in Lanes)
            {
                var r=city.Streets[lane.Road];
                singleFile[lane.Id]=r.OneWay && r.Lanes==1 && r.Class is RoadClass.Local or RoadClass.Collector;
            }
        }

        public bool IsSingleFile(Lane lane) => singleFile!=null && singleFile[lane.Id];
    }
}
