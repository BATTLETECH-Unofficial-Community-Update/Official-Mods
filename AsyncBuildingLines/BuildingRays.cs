using System;
using System.Collections.Generic;
using BattleTech;
using UnityEngine;

namespace AsyncBuildingLines
{
    // Construct on the simulation thread. After publication this object has no references to game objects.
    internal sealed class BuildingMap
    {
        readonly int width, height, cellSize;
        readonly float[] heights;
        readonly string[][] occupants;

        internal BuildingMap(CombatGameState combat)
        {
            var terrain = combat.MapMetaData.mapTerrainDataCells;
            var encounter = combat.EncounterLayerData.mapEncounterLayerDataCells;
            width = terrain.GetLength(1);
            height = terrain.GetLength(0);
            cellSize = MapMetaDataExporter.cellSize;
            heights = new float[width * height];
            occupants = new string[heights.Length][];
            var singleton = new Dictionary<string, string[]>();
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                int index = z * width + x;
                heights[index] = terrain[z,x].cachedHeight;
                var cell = encounter[z,x];
                if (!cell.HasBuilding) continue;
                var hits = cell.buildingList;
                if (hits.Count == 1)
                {
                    string id = hits[0].buildingGuid;
                    if (!singleton.TryGetValue(id, out var ids)) singleton[id] = ids = new[] { id };
                    occupants[index] = ids;
                }
                else occupants[index] = hits.ConvertAll(hit => hit.buildingGuid).ToArray();
            }
        }

        bool Inside(Point p) => p.X >= 1 && p.X < width-1 && p.Z >= 1 && p.Z < height-1;
        Point Cell(Vector3 p) => new Point((int)(height*((p.x+1024f+cellSize*0.5f)/2048f)),
                                           (int)(width*((p.z+1024f+cellSize*0.5f)/2048f)));

        // HBS visits the extra minor-axis cell on the current major-axis step, including the final step.
        static void Trace(Point a, Point b, List<Point> points)
        {
            points.Clear();
            int dx=b.X-a.X, dz=b.Z-a.Z;
            bool steep=Math.Abs(dz)>Math.Abs(dx);
            int major=steep ? a.Z : a.X, last=steep ? b.Z : b.X;
            int minor=steep ? a.X : a.Z;
            int majorStep=last>major ? 1 : -1, minorStep=(steep ? dx : dz)>0 ? 1 : -1;
            float slope=Math.Abs((float)(steep ? dx : dz)/(steep ? dz : dx));
            float error=0f;
            for (; ; major+=majorStep)
            {
                points.Add(steep ? new Point(minor,major) : new Point(major,minor));
                error+=slope;
                while (error>=0.5f)
                {
                    minor+=minorStep;
                    error-=1f;
                    points.Add(steep ? new Point(minor,major) : new Point(major,minor));
                }
                if (major==last) break;
            }
        }

        internal bool Clear(Vector3 from, Vector3 to, string building, float range, List<Point> points, out Vector3 hit)
        {
            hit=from;
            if (Vector3.Distance(from,to)>range) return false;
            Point a=Cell(from), b=Cell(to);
            if (a.X==b.X && a.Z==b.Z) return true;
            Point collision=b;
            if (Inside(a) && Inside(b))
            {
                Trace(a,b,points);
                float y=from.y, step=(to.y-from.y)/points.Count;
                foreach (var p in points)
                {
                    y+=step;
                    int index=p.Z*width+p.X;
                    var ids=occupants[index];
                    if (ids!=null)
                        foreach (string id in ids)
                            if (string.CompareOrdinal(building,0,id,0,Math.Min(building.Length,id.Length))==0)
                                return true;
                    if (heights[index]>y) { collision=p; goto blocked; }
                }
                return true;
            }
            blocked:
            // MapMetaData.getWorldPos returns Vector3.zero outside the terrain array.
            bool inMap=collision.X>=0 && collision.X<width && collision.Z>=0 && collision.Z<height;
            float x=inMap ? collision.X*cellSize-1024f : 0f;
            float z=inMap ? collision.Z*cellSize-1024f : 0f;
            float fraction=((x-from.x)/(to.x-from.x)+(z-from.z)/(to.z-from.z))*0.5f;
            hit=new Vector3(x,from.y+(to.y-from.y)*fraction,z);
            return false;
        }
    }
}
