using System;

namespace SyntyGame.Procgen
{
    /// <summary>
    /// Tunable numbers for the Milestone 1 suburb quadrant. Defaults follow the design brief:
    /// 25 x 40 m lots, 20 m side-street corridors with 10 m roads, a 25 m main corridor with a 15 m road, 7.5 m setback, 40 x 40 m end lots,
    /// 30 m square court, all on the 2.5 m POLYGON building grid.
    ///
    /// Quadrant shape (west to east):  [end lots][side lots x N][main street corridor]
    /// Quadrant shape (south to north): side streets stacked every (corridor + 2 * lot depth) metres.
    /// With defaults that is 140 m wide and 300 m tall.
    /// </summary>
    [Serializable]
    public class NeighborhoodSettings
    {
        public float gridSize = 2.5f;

        public int sideStreetCount = 3;
        public int lotsPerSide = 3;

        public float lotWidth = 25f;      // frontage along the street
        public float lotDepth = 40f;
        public float endLotSize = 40f;    // square lot at the dead end, facing east

        public float sideCorridorWidth = 20f;
        public float sideRoadWidth = 10f;
        public float mainCorridorWidth = 25f; // 15 m road (two 3.75 m lanes each way) + 5 m verges
        public float mainRoadWidth = 15f;

        public float setback = 7.5f;      // from the front lot line to the house front

        public bool includeCulDeSac = true;
        /// <summary>Which side street ends in a square court. -1 = pick one from the seed.</summary>
        public int culDeSacStreet = -1;
        public float courtSize = 30f;

        public float drivewayWidth = 5f;  // POLYGON Town driveway/sidewalk tiles are 5 m
        public float drivewayInset = 0f;  // gap between the lot side line and the driveway
        public float drivewayDepthPastSetback = 7.5f; // how far the driveway runs alongside the house

        public bool fenceFrontYards = false;
        public float shedChance = 0.6f;
        public float backYardMargin = 10f; // the house zone stops this far from the back lot line
        public float garageDepthFromBack = 9.5f; // detached garage front line, measured from the back lot line
        public float garageChance = 0.5f;  // lots with a detached garage get a driveway running to it
        public float houseSideClearance = 0.5f; // gap between the house zone and the driveway / lot side

        public float sidewalkTileSize = 5f;
        public bool lampsOnMainStreet = true;
        public float mainStreetLampSpacing = 30f;
        public float lampKerbOffset = 0.6f; // lamp distance back from the road edge

        public float StreetPitch => sideCorridorWidth + 2f * lotDepth;
        public float QuadrantWidth => endLotSize + lotsPerSide * lotWidth + mainCorridorWidth;
        public float QuadrantDepth => sideStreetCount * StreetPitch;
    }
}

