
using System;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    [Serializable]
    public sealed class WorldDefinition
    {
        [Serializable]
        public struct Junction
        {
            public Vector3 Position;
            public Control Control;
        }

        [Serializable]
        public struct Street
        {
            public int From, To, Lanes;
            public float Speed, Bend;
            public bool Freeway, OneWay;
            public string Name;
        }

        public int Version = 1;
        public Junction[] Junctions;
        public Street[] Streets;
        public int Home, Work;

        public static WorldDefinition Capture(City city)
        {
            var data = new WorldDefinition
            {
                Home = city.Home, Work = city.Work,
                Junctions = new Junction[city.Nodes.Count], Streets = new Street[city.Streets.Count]
            };
            for (int i = 0; i < data.Junctions.Length; i++)
                data.Junctions[i] = new Junction { Position = CityGeometry.Unity(city.Nodes[i]), Control = city.Controls[i] };
            for (int i = 0; i < data.Streets.Length; i++)
            {
                var street = city.Streets[i];
                data.Streets[i] = new Street { From = street.From, To = street.To, Lanes = street.Lanes,
                    Speed = street.Speed, Bend = street.Bend, Freeway = street.Freeway, OneWay = street.OneWay,
                    Name = street.Name };
            }
            return data;
        }

        public City Materialize()
        {
            if (Version != 1 || Junctions == null || Streets == null ||
                Home < 0 || Work < 0 || Home >= Junctions.Length || Work >= Junctions.Length || Home == Work)
                throw new ArgumentException("Invalid version, junctions, streets or commute endpoints.");
            var city = new City { Home = Home, Work = Work };
            foreach (var junction in Junctions)
            {
                city.Nodes.Add(CityGeometry.Numeric(junction.Position));
                city.Controls.Add(junction.Control);
            }

            foreach (var street in Streets)
            {
                if (street.From < 0 || street.To < 0 || street.From >= Junctions.Length ||
                    street.To >= Junctions.Length || street.From == street.To || street.Lanes < 1 ||
                    street.Speed <= 0 || street.Lanes > 5)
                    throw new ArgumentException("Invalid street from " + street.From + " to " + street.To);
                city.Road(street.From, street.To, street.Speed, street.Lanes, street.Bend,
                    street.Freeway, street.OneWay, name: street.Name);
            }
            return city;
        }
    }
}

