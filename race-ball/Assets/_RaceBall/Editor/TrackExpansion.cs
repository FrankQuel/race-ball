using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RaceBall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    internal static class TrackExpansion
    {
        private const string Assets = "Assets/_RaceBall/";

        public static void ExtendAll()
        {
            for (int i = 0; i < 4; i++) Extend(i);
            EditorSceneManager.OpenScene(Assets + "Scenes/Menus/TitleScreen.unity");
            AssetDatabase.SaveAssets();
        }

        public static void EnhanceRoutes()
        {
            for(int i=0;i<4;i++)
            {
                var scene = EditorSceneManager.OpenScene(Assets + $"Scenes/Tracks/Track{i+1:00}.unity");
                var route = Object.FindAnyObjectByType<TrackRoute>();
                var race = Object.FindAnyObjectByType<TrackRace>();
                var approach = Object.FindObjectsByType<TrackGate>().Single(g => g.name == "Finish Trigger");
                Vector3 origin = race.Player.transform.position;
                Physics.SyncTransforms();
                Vector3[] path = i switch
                {
                    0 => new Vector3[] { new(0,32.52f,19),new(2,32.52f,32),new(7,33.52f,43),new(15,36.52f,54),new(21,36.52f,65),
                        new(23,36.52f,75),new(23,36.52f,94),new(23,36.52f,104),new(23,37.13f,110.7f),new(23,35.72f,117),
                        new(23,34.52f,131),new(29,31.52f,145),new(39,30.52f,159),new(41,30.52f,169) },
                    2 => new Vector3[] { new(0,51.52f,18),new(0,45.52f,34),new(5,36.52f,49),new(13,30.52f,59),new(24,29.52f,65),
                        new(37,29.52f,65),new(47,29.52f,65),new(49,29.96f,65),new(56,28.72f,65),new(64,28.72f,65),
                        new(66,28.72f,68.3f),new(75,28.62f,68.3f),new(78,28.72f,66.8f),new(90,28.72f,65),new(103,26.52f,68),
                        new(111,21.52f,77),new(113,20.52f,88),new(111,20.52f,101),new(103,21.52f,110),new(96,23.52f,121),
                        new(96,23.52f,141),new(96,23.52f,150) },
                    _ => LegacyWaypoints(i)
                };
                if(path.Length>0)
                {
                    Vector3[] existing=route.waypoints;
                    int startExtension=Array.FindIndex(existing,1,p=>Vector3.Distance(p,route.checkpoints[approach.CheckpointIndex])<.62f);
                    if(startExtension>=1)
                    {
                        if (i is 1 or 3) AlignExtension(route, approach, startExtension, i == 1 ? Vector3.forward : Vector3.left);
                        route.waypoints=new[]{origin}.Concat(path).Concat(existing.Skip(startExtension)).ToArray();
                    }
                    route.startForward=i is 1 or 3 ? Vector3.forward : InitialForward(origin,path);
                }
                Debug.Log($"RACEBALL {scene.name} bot navigation {path.Length} approach samples; route has {route.waypoints.Length} samples.");
                DressExtension(i,route);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            EditorSceneManager.OpenScene(Assets + "Scenes/Menus/TitleScreen.unity");
            AssetDatabase.SaveAssets();
        }

        private static Vector3[] LegacyWaypoints(int track)
        {
            // Follow the road decks through the imported track pieces. The tunnel roofs and
            // elevated obstacle platforms do not always belong to the driveable lane.
            return track == 1
                ? new Vector3[] {
                    new(3.13f,16.77f,24), new(1,16.77f,29.62f), new(-9.87f,20.77f,30.62f),
                    new(-21,24.77f,33), new(-22.87f,28.77f,43.62f), new(-25,32.77f,56.62f),
                    new(-35.87f,36.77f,56.62f), new(-48.5f,40.77f,60), new(-48.87f,44.77f,69.62f),
                    new(-51,48.77f,82.62f), new(-62,48.77f,82.62f), new(-76,50.6f,82.62f),
                    new(-95,51.12f,82.62f), new(-98.87f,51.12f,86), new(-98.87f,51.12f,100),
                    new(-98.87f,52.6f,111), new(-98.87f,53.12f,126), new(-100,53.12f,132.62f),
                    new(-120,53.12f,132.62f), new(-144,53.12f,132.62f), new(-157,53.12f,133.5f),
                    new(-159.87f,53.12f,141), new(-159.87f,53.12f,160), new(-162,53.12f,180.6f),
                    new(-174,49,180.62f), new(-189.37f,38.87f,180.62f), new(-200,38.87f,181.7f),
                    new(-202.37f,34.87f,193.62f), new(-205,30.87f,206.62f), new(-215.37f,26.87f,206.62f),
                    new(-228,22.87f,209), new(-228.37f,18.87f,219.62f), new(-231,14.87f,232.62f),
                    new(-241.37f,10.87f,232.62f), new(-254,6.87f,236), new(-254.37f,6.87f,241)
                }
                : new Vector3[] {
                    new(3.13f,16.77f,27), new(3.13f,16.77f,44), new(3.13f,13.77f,60),
                    new(3.13f,10.77f,87), new(3.13f,10.77f,103), new(3.13f,13.77f,120),
                    new(3.13f,16.77f,140), new(3.13f,16.77f,161), new(3.13f,16.77f,185),
                    new(3.13f,16.77f,213), new(3.13f,16.77f,241), new(3.13f,16.5f,267),
                    new(3.13f,16.77f,289), new(3.13f,16.77f,326), new(3.13f,16.77f,346),
                    new(3.13f,16.77f,365), new(5.5f,16.77f,381), new(24,16.77f,382.37f),
                    new(51,16.77f,382.37f), new(70,16.77f,379.9f), new(87,16.77f,379.9f),
                    new(119,16.77f,380), new(143,16.77f,382.37f), new(169,16.77f,382.37f),
                    new(194,16.77f,382.37f), new(197.13f,16.77f,373), new(197.13f,16.77f,350),
                    new(197.13f,16.77f,326), new(197.13f,16.77f,300), new(197.13f,16.77f,275),
                    new(197.13f,18.2f,252), new(197.13f,20.77f,221), new(197.13f,21,201),
                    new(197.13f,19.77f,169), new(197.13f,18.27f,143), new(197.13f,13.77f,120),
                    new(197.13f,10.77f,98), new(197.13f,10.77f,79), new(197.13f,13.77f,59),
                    new(197.13f,16.77f,39), new(197.13f,16.77f,13), new(195,16.77f,-7.38f),
                    new(175,16.77f,-7.38f), new(157,16.77f,-7.38f), new(146,20.87f,-7.38f),
                    new(128,25,-7.54f), new(111,25,-7.54f), new(91,25,-7.38f),
                    new(74,25,-7.38f), new(55,25,-7.38f)
                };
        }

        private static void AlignExtension(TrackRoute route, TrackGate approach, int startExtension, Vector3 heading)
        {
            Vector3 origin = route.checkpoints[approach.CheckpointIndex];
            Vector3 currentHeading = Flatten(route.waypoints[startExtension + 1] - origin);
            Quaternion rotation = Quaternion.FromToRotation(currentHeading, heading);
            if (Quaternion.Angle(Quaternion.identity, rotation) < .1f) return;

            Vector3 RotatePoint(Vector3 position) => origin + rotation * (position - origin);
            route.transform.SetPositionAndRotation(RotatePoint(route.transform.position), rotation * route.transform.rotation);
            for (int i = startExtension; i < route.waypoints.Length; i++)
                route.waypoints[i] = RotatePoint(route.waypoints[i]);
            for (int i = approach.CheckpointIndex + 1; i < route.checkpoints.Length; i++)
                route.checkpoints[i] = RotatePoint(route.checkpoints[i]);
            approach.transform.rotation = Quaternion.LookRotation(heading);

            foreach (var mover in route.GetComponentsInChildren<TrackMover>())
            {
                var serialized = new SerializedObject(mover);
                var travel = serialized.FindProperty("travel");
                travel.vector3Value = rotation * travel.vector3Value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void DressExtension(int index,TrackRoute route)
        {
            if(route.transform.Find("Extension scenery")!=null)return;
            var art = new GameObject("Extension scenery").transform;
            art.SetParent(route.transform);
            var background = MaterialFor(index,"Atmosphere",index switch
            {
                0=>new Color(.66f,.79f,.94f),1=>new Color(.047f,.07f,.17f),2=>new Color(.36f,.085f,.041f),_=>new Color(.20f,.18f,.36f)
            },index==2?.7f:0f);
            Material light = MaterialFor(index,"Environment beacon",index is 0 or 1?new Color(.03f,.58f,1):new Color(1,.37f,.09f),1.7f);
            Material magma = AssetDatabase.LoadAssetAtPath<Material>(Assets+"Art/Materials/Environment/Magma Surface.mat");
            for(int i=route.checkpoints.Length>10?5:3;i<route.checkpoints.Length-1;i+=2)
            {
                Vector3 at=route.checkpoints[i];
                Vector3 tangent=Flatten(route.checkpoints[i+1]-at).normalized;
                Vector3 lateral=Vector3.Cross(Vector3.up,tangent);
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 p=at+lateral*side*(30f+i*1.2f)-Vector3.up*(index==0?15:7);
                    if(index is 0 or 3)
                    {
                        GameObject mass=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        mass.name=index==0?"Cloud bank":"Orbital module";
                        mass.transform.SetParent(art);
                        mass.transform.position=p;
                        mass.transform.localScale=index==0?new Vector3(22f,8f,18f):new Vector3(17,17,17);
                        mass.GetComponent<Renderer>().sharedMaterial=background;
                        Object.DestroyImmediate(mass.GetComponent<Collider>());
                        if(index==3) Part("Orbital shell band",art,p, new Vector3(18,.36f,18),Quaternion.Euler(0,0,15f),light,false);
                    }
                    else Architecture(art,p,lateral*side,index,background,light);
                }
                if(index==2 && magma!=null)
                    Part("Molten channel",art,at-Vector3.up*17f,new Vector3(340,1,298),Quaternion.identity,magma,false);
            }
        }

        private static void Extend(int index)
        {
            Scene scene = EditorSceneManager.OpenScene(Assets + $"Scenes/Tracks/Track{index + 1:00}.unity");
            if (Object.FindAnyObjectByType<TrackRoute>() != null) return;
            TrackRace race = Object.FindAnyObjectByType<TrackRace>();
            TrackGate finish = Object.FindObjectsByType<TrackGate>().Single(gate => gate.CheckpointIndex == 0);
            int ordinal = Object.FindObjectsByType<TrackGate>().Max(gate => gate.CheckpointIndex);

            Physics.SyncTransforms();
            Vector3 root = finish.transform.position;
            Vector3 forward = Flatten(finish.transform.forward).normalized;
            if (forward.sqrMagnitude < .5f) forward = Vector3.forward;
            Vector3 spawn = race.Player.transform.position;
            var movers = new List<Vector3> { spawn };
            var marks = new List<Vector3> { spawn };
            TrackGate[] originals = Object.FindObjectsByType<TrackGate>().Where(g => g.CheckpointIndex > 0).OrderBy(g => g.CheckpointIndex).ToArray();
            foreach (TrackGate gate in originals) marks.Add(gate.transform.position);

            // Reconstruct an approximate path on the existing drivable surfaces for offline agents.
            Vector3[] oldPath = FindOldPath(scene, spawn, root);
            if (oldPath.Length > 0) movers.AddRange(oldPath);
            else movers.AddRange(originals.Select(g => g.transform.position + Vector3.up));
            if (Physics.Raycast(root + 5f * Vector3.up, Vector3.down, out RaycastHit hit, 20f, 1 << 6, QueryTriggerInteraction.Ignore))
                root.y = hit.point.y;
            else root.y -= index is 0 or 2 ? 0f : 1.7f;

            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            if (oldPath.Length > 3)
            {
                Vector3 approach = Flatten(root - oldPath[Mathf.Max(0, oldPath.Length - 4)]);
                if (Vector3.Dot(approach, forward) < 0f) { forward = -forward; side = -side; }
            }

            var extension = new GameObject("Phase 3 · Extended Circuit").transform;
            var route = extension.gameObject.AddComponent<TrackRoute>();
            route.startForward = InitialForward(spawn, oldPath);
            Material deck = MaterialFor(index, "Deck", new[] { new Color(.30f,.48f,.72f), new Color(.15f,.22f,.44f), new Color(.24f,.21f,.24f), new Color(.20f,.17f,.40f) }[index], 0f);
            Material edge = MaterialFor(index, "Edge", new[] { new Color(.06f,.65f,1f), new Color(.12f,.77f,1f), new Color(1f,.27f,.045f), new Color(1f,.58f,.10f) }[index], 1.75f);
            Material risk = MaterialFor(index, "Shortcut", new Color(1,.36f,.05f), 1.4f);
            Material obstacle = MaterialFor(index, "Obstacle", new[] { new Color(.6f,.26f,.11f), new Color(.54f,.17f,.82f), new Color(.17f,.56f,.82f), new Color(.42f,.19f,.76f) }[index], .75f);

            float width = new[] { 9f, 8f, 6.9f, 6.2f }[index];
            float span = new[] { 19f, 17f, 18.5f, 17.5f }[index];
            int stages = new[] { 12, 10, 12, 10 }[index];
            Vector3 cursor = root - forward * 2.5f;
            int arrival = ++ordinal;
            SetGate(finish, race, arrival, AddSpawn(extension, root + forward * 3f));
            marks.Add(root);
            movers.Add(root + Vector3.up * .53f);
            Vector3 entry = root + forward * 22f;
            Deck(extension, cursor, entry, width, deck, edge, true);
            movers.Add(entry + Vector3.up * .53f);
            cursor = entry;
            float pathLength = 25f;

            for (int stage = 0; stage < stages; stage++)
            {
                float turn = stage % 2 == 0 ? 1 : -1;
                Vector3 S(float x, float y, float z) => cursor + side * x * turn + Vector3.up * y + forward * z;
                float h = index + 2;
                Vector3[] path =
                {
                    cursor, S(0,0,span), S(14+index*3, h, span*2), S(27+index*4,h*1.8f,span*2.9f),
                    S(30+index*5,h*.5f,span*3.9f), S(17,h*-.45f,span*4.8f),
                    S(4,0,span*5.7f), S(0,0,span*6.6f)
                };
                bool shortcut = stage == 2 || stage == stages - 4;
                bool gap = stage % 3 == 2 || stage == stages - 1;
                for (int p = 0; p + 1 < path.Length; p++)
                {
                    bool narrow = p == 4 || p == 5;
                    float lane = narrow ? width - .65f - index * .20f : width;
                    bool rails = index < 2 || !narrow;
                    Vector3 a = path[p], b = path[p + 1];
                    if (gap && p == 5)
                    {
                        Vector3 mid = Vector3.Lerp(a, b, .5f);
                        Vector3 direction = (b-a).normalized;
                        float opening = (2.3f + index * .69f) * .5f;
                        Vector3 lip = mid - direction * opening;
                        Vector3 landing = mid + direction * opening;
                        Deck(extension, a, lip, lane, deck, edge, false);
                        Deck(extension, landing, b, lane, deck, edge, false);
                        Part("Jump approach marking", extension, lip - direction * 1.0f + Vector3.up * .02f,
                            new Vector3(lane * .8f,.07f,.45f), Quaternion.LookRotation(direction), risk, false);
                        movers.Add(lip + Vector3.up * .52f);
                        movers.Add(landing + Vector3.up * .52f);
                    }
                    else Deck(extension, a, b, lane, deck, edge, rails);
                    pathLength += Vector3.Distance(a,b);
                    movers.Add(b + Vector3.up*.52f);
                }
                if (stage % 2 == 0 || stage >= stages - 2)
                    Hazard(extension, Vector3.Lerp(path[2],path[3],.65f), path[3]-path[2], width, index, stage, obstacle);
                if (index > 0 && (stage + 1) % 3 == 0) Tunnel(extension,path[3],path[4],width,edge,deck);
                if (stage % 4 == 0) Architecture(extension, path[4], side * turn, index, deck, edge);

                int next = ++ordinal;
                Gate(extension, "Main checkpoint " + next, path[4], path[5]-path[4], width, race, next, edge);
                marks.Add(path[4]);
                if (shortcut)
                {
                    Vector3 a = path[1], end = path[6];
                    Vector3 shortcutMid = Vector3.Lerp(a,end,.52f);
                    float riskWidth = 4.35f - index*.43f;
                    Vector3 shortcutHeading = (end-a).normalized;
                    Deck(extension,a,shortcutMid,riskWidth,deck,risk,false);
                    Deck(extension,shortcutMid,end,riskWidth,deck,risk,false);
                    Hazard(extension, shortcutMid - shortcutHeading * 5f, shortcutHeading, riskWidth, index + 1, stage+2, risk);
                    Gate(extension,"Shortcut checkpoint " + next, shortcutMid, shortcutHeading, riskWidth, race,next,risk);
                    Sign(extension,a+side*turn*2.4f,"SHORTCUT",shortcutHeading,risk);
                }
                cursor = path[^1];
            }

            Vector3 finishAt = cursor + forward * 13f;
            Deck(extension,cursor,finishAt + forward*6,width+1.3f,deck,edge,true);
            Gate(extension,"Extended Finish",finishAt,forward,width+1.3f,race,0,edge);
            movers.Add(finishAt + Vector3.up * .5f);
            marks.Add(finishAt);
            route.required = ordinal;
            route.checkpoints = marks.ToArray();
            route.waypoints = movers.ToArray();
            Debug.Log($"{scene.name}: extension {Mathf.RoundToInt(pathLength)} m, {ordinal} required gates, two alternate gates, source navigation {oldPath.Length} samples");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static Vector3 Flatten(Vector3 v) => new(v.x,0,v.z);
        private static Vector3 InitialForward(Vector3 spawn, Vector3[] points)
        {
            if (points.Length > 1)
            {
                Vector3 v = Flatten(points[Mathf.Min(4, points.Length - 1)] - spawn).normalized;
                if (v.sqrMagnitude > .5f) return v;
            }
            return Vector3.forward;
        }

        private static Vector3[] FindOldPath(Scene scene, Vector3 start, Vector3 end)
        {
            Collider[] geometry = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Collider>())
                .Where(c => !c.isTrigger && c.gameObject.layer == 6 && c.bounds.size.sqrMagnitude > 1 && !c.GetComponentInParent<TrackRoute>()).ToArray();
            if (geometry.Length == 0) return Array.Empty<Vector3>();
            Bounds bounds = geometry[0].bounds;
            foreach (var c in geometry) bounds.Encapsulate(c.bounds);
            float step = Mathf.Clamp(Mathf.Sqrt(bounds.size.x * bounds.size.z / 12000f), 2.6f, 5f);
            int nx = Mathf.CeilToInt(bounds.size.x / step)+1, nz = Mathf.CeilToInt(bounds.size.z / step)+1;
            if (nx*nz>65000) return Array.Empty<Vector3>();
            var grid = new List<int>[nx*nz];
            var nodes = new List<(Vector3 pos,int x,int z)>();
            var hits = new RaycastHit[24];
            for (int z=0;z<nz;z++) for(int x=0;x<nx;x++)
            {
                var top=new Vector3(bounds.min.x+x*step,bounds.max.y+6,bounds.min.z+z*step);
                int layer=1<<6;
                int count=Physics.RaycastNonAlloc(top,Vector3.down,hits,bounds.size.y+12,layer,QueryTriggerInteraction.Ignore);
                for(int j=0;j<count;j++)
                {
                    var hit=hits[j];
                    if(hit.normal.y<.40f || hit.collider.GetComponentInParent<TrackRoute>()) continue;
                    var occupied=grid[z*nx+x]??=new List<int>(2);
                    if (occupied.Any(k => Mathf.Abs(nodes[k].pos.y - hit.point.y) < .55f)) continue;
                    occupied.Add(nodes.Count);
                    nodes.Add((hit.point + Vector3.up*.52f,x,z));
                }
            }
            if(nodes.Count<2) return Array.Empty<Vector3>();
            int first=0,last=0;
            for(int i=1;i<nodes.Count;i++)
            {
                if((nodes[i].pos-start).sqrMagnitude<(nodes[first].pos-start).sqrMagnitude) first=i;
                if((nodes[i].pos-end).sqrMagnitude<(nodes[last].pos-end).sqrMagnitude) last=i;
            }
            var open=new List<int>{first};
            var seen=new bool[nodes.Count];
            var distance=Enumerable.Repeat(float.PositiveInfinity,nodes.Count).ToArray();
            var previous=Enumerable.Repeat(-1,nodes.Count).ToArray();
            distance[first]=0;
            while(open.Count>0)
            {
                int chosen=0;
                for(int i=1;i<open.Count;i++)
                    if(distance[open[i]]+(nodes[open[i]].pos-end).magnitude<distance[open[chosen]]+(nodes[open[chosen]].pos-end).magnitude) chosen=i;
                int at=open[chosen]; open.RemoveAt(chosen);
                if(seen[at])continue;
                if(at==last) break;
                seen[at]=true;
                var current=nodes[at];
                for(int dz=-5;dz<=5;dz++) for(int dx=-5;dx<=5;dx++)
                {
                    int x=current.x+dx,z=current.z+dz;
                    if((dx==0&&dz==0)||x<0||z<0||x>=nx||z>=nz||grid[z*nx+x]==null) continue;
                    foreach(int neighbor in grid[z*nx+x])
                    {
                        if(seen[neighbor])continue;
                        Vector3 delta=nodes[neighbor].pos-current.pos;
                        float horizontal=Flatten(delta).magnitude;
                        if(delta.y>Mathf.Min(7.5f,horizontal*.75f+1.4f)||delta.y < -Mathf.Min(17f,horizontal*1.33f+2f)
                            ||horizontal>step*5.4f)continue;
                        float cost=delta.magnitude * (Mathf.Max(Mathf.Abs(dx),Mathf.Abs(dz))>2?2.6f:Mathf.Abs(dx)>1||Mathf.Abs(dz)>1?1.36f:1f);
                        if(distance[neighbor]<=distance[at]+cost)continue;
                        distance[neighbor]=distance[at]+cost;
                        previous[neighbor]=at;
                        open.Add(neighbor);
                    }
                }
            }
            if(previous[last]<0) return Array.Empty<Vector3>();
            var path=new List<Vector3>();
            for(int at=last;at>=0;at=previous[at]) path.Add(nodes[at].pos);
            path.Reverse();
            return path.ToArray();
        }

        private static void Deck(Transform group,Vector3 a,Vector3 b,float width,Material deck,Material edge,bool rails)
        {
            Vector3 diff=b-a;
            Quaternion angle=Quaternion.LookRotation(diff,Vector3.up);
            Vector3 c=(a+b)*.5f;
            Part("Driveable deck",group,c-angle*Vector3.up*.34f,new Vector3(width,.68f,diff.magnitude+.28f),angle,deck,true).layer=6;
            for(int s=-1;s<=1;s+=2)
            {
                Vector3 rim=c+angle*new Vector3(s*(width*.5f-.08f),rails?.37f:.055f,0);
                Part("Illuminated border",group,rim,new Vector3(.13f,.09f,diff.magnitude+.22f),angle,edge,false);
                if(rails) Part("Low guard rail",group,rim-angle*Vector3.up*.16f,new Vector3(.19f,.36f,diff.magnitude+.1f),angle,deck,true);
            }
        }

        private static GameObject Part(string name,Transform group,Vector3 position,Vector3 size,Quaternion rotation,Material material,bool solid)
        {
            GameObject obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name=name;
            obj.transform.SetParent(group);
            obj.transform.SetPositionAndRotation(position,rotation);
            obj.transform.localScale=size;
            obj.GetComponent<Renderer>().sharedMaterial=material;
            if(!solid)Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }

        private static void Hazard(Transform group,Vector3 position,Vector3 heading,float width,int difficulty,int type,Material material)
        {
            var pivot=new GameObject("Synchronized obstacle").transform;
            pivot.SetParent(group);
            pivot.SetPositionAndRotation(position+Vector3.up*.53f,Quaternion.LookRotation(Flatten(heading)));
            Rigidbody body=pivot.gameObject.AddComponent<Rigidbody>();
            body.isKinematic=true;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            var bar=Part("Hazard collision",pivot,pivot.position,new Vector3(width*.56f,.70f,.55f),pivot.rotation,material,true);
            bar.layer=6;
            var parameters=new SerializedObject(pivot.gameObject.AddComponent<TrackMover>());
            if(type%3==0)
                parameters.FindProperty("travel").vector3Value=pivot.right * width*.29f;
            else if(type%3==1)
                parameters.FindProperty("spinDegreesPerSecond").floatValue=35+12*difficulty;
            else
            {
                parameters.FindProperty("travel").vector3Value=Vector3.up*(1.4f+difficulty*.20f);
                parameters.FindProperty("swingDegrees").floatValue=12+difficulty*5;
            }
            parameters.FindProperty("periodSeconds").floatValue=4.5f-difficulty*.48f;
            parameters.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Tunnel(Transform group,Vector3 from,Vector3 to,float width,Material light,Material deck)
        {
            Quaternion turn=Quaternion.LookRotation(Flatten(to-from));
            for(int i=1;i<=3;i++)
            {
                Vector3 p=Vector3.Lerp(from,to,i*.24f);
                Part("Tunnel arch roof",group,p+Vector3.up*3.2f,new Vector3(width+1,.34f,.66f),turn,light,false);
                for(int s=-1;s<=1;s+=2)
                    Part("Tunnel upright",group,p+turn*new Vector3(s*(width*.5f+.37f),1.6f,0),new Vector3(.37f,3.4f,.62f),turn,deck,false);
            }
        }

        private static void Architecture(Transform group,Vector3 place,Vector3 side,int difficulty,Material body,Material lights)
        {
            for(int i=0;i<3;i++)
            {
                Vector3 p=place+side*(22f+12*i)+Vector3.forward*(8*i);
                float h=14+8*i+difficulty*4;
                Part("Suspended structure",group,p-Vector3.up*(h*.37f),new Vector3(8+2*i,h,8),Quaternion.Euler(0,13*i,0),body,false);
                Part("Architectural light",group,p+Vector3.up*(h*.15f),new Vector3(8.3f+2*i,.18f,8.3f),Quaternion.Euler(0,13*i,0),lights,false);
            }
        }

        private static void Gate(Transform group,string name,Vector3 at,Vector3 direction,float width,TrackRace race,int index,Material color)
        {
            Quaternion angle=Quaternion.LookRotation(Flatten(direction));
            var obj=new GameObject(name,typeof(BoxCollider),typeof(TrackGate));
            obj.transform.SetParent(group);
            obj.transform.SetPositionAndRotation(at,angle);
            var trigger=obj.GetComponent<BoxCollider>();
            trigger.isTrigger=true;
            trigger.center=new Vector3(0,1.5f,0);
            trigger.size=new Vector3(width,3.4f,2.8f);
            Part("Gate stripe",group,at+Vector3.up*.035f,new Vector3(width,.07f,.36f),angle,color,false);
            for(int s=-1;s<=1;s+=2)
                Part("Gate beacon",group,at+angle*new Vector3(s*(width*.5f+.14f),1.35f,0),new Vector3(.18f,2.7f,.21f),angle,color,false);
            SetGate(obj.GetComponent<TrackGate>(),race,index,AddSpawn(group,at+Flatten(direction).normalized*1.4f));
        }

        private static Transform AddSpawn(Transform group,Vector3 at)
        {
            var spawn=new GameObject("Route respawn").transform;
            spawn.SetParent(group);
            spawn.position=at + Vector3.up*.59f;
            return spawn;
        }

        private static void SetGate(TrackGate gate,TrackRace race,int index,Transform spawn)
        {
            var data=new SerializedObject(gate);
            data.FindProperty("race").objectReferenceValue=race;
            data.FindProperty("checkpointIndex").intValue=index;
            data.FindProperty("respawnPoint").objectReferenceValue=spawn;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Sign(Transform group,Vector3 at,string message,Vector3 forward,Material lights)
        {
            Quaternion rotation=Quaternion.LookRotation(forward);
            Part("Shortcut signpost",group,at+Vector3.up*.55f,new Vector3(.12f,1.1f,.12f),rotation,lights,false);
            var sign=new GameObject(message).AddComponent<TextMesh>();
            sign.transform.SetParent(group);
            sign.transform.SetPositionAndRotation(at+Vector3.up*1.35f,rotation);
            sign.text=message;
            sign.characterSize=.22f;
            sign.anchor=TextAnchor.MiddleCenter;
            sign.fontSize=48;
            sign.color=new Color(1f,.57f,.15f);
        }

        private static Material MaterialFor(int stage,string role,Color color,float emission)
        {
            string folder=Assets+"Art/Materials/Tracks";
            string path=$"{folder}/Track{stage+1:00} Extended {role}.mat";
            Material asset=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(asset!=null)return asset;
            asset=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=color};
            asset.SetFloat("_Metallic",.43f);
            asset.SetFloat("_Smoothness",.5f);
            if(emission>0)
            {
                asset.SetColor("_EmissionColor",color*emission);
                asset.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;
                asset.EnableKeyword("_EMISSION");
            }
            AssetDatabase.CreateAsset(asset,path);
            return asset;
        }
    }
}
