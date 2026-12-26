using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace RollInput
{
    // A revision identifies a delivered observation, not an input or a game tick.
    public sealed class MapSession
    {
        string level, revision, terrain;
        Dictionary<string, string> previous;
        readonly Dictionary<int, string> labels = new Dictionary<int, string>();
        readonly StringBuilder events = new StringBuilder();
        Dictionary<int, SausageInfo> before;

        public void Reset()
        {
            level = revision = terrain = null;
            previous = null;
            labels.Clear();
            events.Length = 0;
            before = null;
        }

        internal string Label(int id)
        {
            string name;
            if (!labels.TryGetValue(id, out name)) labels[id] = name = "S" + (labels.Count + 1);
            return name;
        }

        public void BeginBatch(List<SausageInfo> sausages)
        {
            events.Length = 0;
            before = new Dictionary<int, SausageInfo>();
            foreach (SausageInfo s in sausages) before[s.EntityId] = s;
        }

        public void AfterStep(int step, List<SausageInfo> sausages)
        {
            if (before == null) return;
            foreach (SausageInfo s in sausages)
            {
                SausageInfo old;
                if (before.TryGetValue(s.EntityId, out old))
                {
                    bool roll = old.Flipped != s.Flipped;
                    int dx, dy;
                    ObserveFormatter.DirOffset(s.Dir, out dx, out dy);
                    Face(step, s, s.X, s.Y, "top", roll ? old.BottomAtPos : old.TopAtPos, s.TopAtPos);
                    Face(step, s, s.X, s.Y, "bottom", roll ? old.TopAtPos : old.BottomAtPos, s.BottomAtPos);
                    Face(step, s, s.X+dx, s.Y+dy, "top", roll ? old.BottomAtEnd : old.TopAtEnd, s.TopAtEnd);
                    Face(step, s, s.X+dx, s.Y+dy, "bottom", roll ? old.TopAtEnd : old.BottomAtEnd, s.BottomAtEnd);
                }
                before[s.EntityId] = s;
            }
        }

        void Face(int step, SausageInfo s, int x, int y, string side, string from, string to)
        {
            if (from == to || to == "raw") return;
            events.AppendFormat("\n  {0} {1} ({2},{3},{4}) {5} {6}>{7}", step, Label(s.EntityId), x, y, s.Z, side, from, to);
        }

        public string Render(BoardSnapshot snap, string request)
        {
            string key = snap.Scene + "|" + snap.LevelName;
            if (level != null && key != level) Reset();
            level = key;
            string output;
            if (request.Contains(" full"))
            {
                revision = null;
                output = ObserveFormatter.Format(snap);
            }
            else output = ObserveFormatter.Format(snap, this, request);
            if (output.IndexOf("rev=") < 0) revision = null;
            if (events.Length != 0)
            {
                output += "\nevents:" + events;
                events.Length = 0;
            }
            return output;
        }

        internal string Publish(string heading, string layout, string map,
            Dictionary<string, string> entities, string request, bool stable)
        {
            string next = Guid.NewGuid().ToString("N").Substring(0, 12);
            StringBuilder full = new StringBuilder(heading).Append(" rev=").Append(next).Append(map);
            foreach (KeyValuePair<string,string> pair in entities)
                full.Append('\n').Append(pair.Key).Append(' ').Append(pair.Value);
            string output = full.ToString();
            if (stable && revision != null && layout == terrain &&
                (" " + request + " ").Contains(" delta=" + revision + " "))
            {
                StringBuilder delta = new StringBuilder("scene: level delta=").Append(revision).Append(" rev=").Append(next);
                foreach (KeyValuePair<string,string> pair in entities)
                {
                    string old;
                    previous.TryGetValue(pair.Key, out old);
                    if (old != pair.Value)
                        delta.Append('\n').Append(pair.Key).Append(' ').Append(old ?? "-").Append(" -> ").Append(pair.Value);
                }
                foreach (string name in previous.Keys)
                    if (!entities.ContainsKey(name)) delta.Append('\n').Append(name).Append(" removed");
                if (delta.ToString().IndexOf('\n') < 0) delta.Append("\nunchanged");
                if (delta.Length < full.Length) output = delta.ToString();
            }
            previous = entities;
            terrain = layout;
            revision = stable ? next : null;
            return output;
        }
    }

    public static partial class ObserveFormatter
    {
        static void Overlay(Dictionary<long,string> cells, int x, int y, string label)
        {
            string old;
            long k = Key(x,y);
            cells[k] = cells.TryGetValue(k, out old) ? old + "/" + label : label;
        }

        static string Compact(BoardSnapshot s, MapSession session, string request, string state,
            int x0, int x1, int y0, int y1, int minH, int maxH,
            Dictionary<long,ColumnInfo> columns, Dictionary<long,BlockOverlay> blocks,
            Dictionary<long,string> entries, List<NormSausage> sausages, int lost, string details)
        {
            string heading = "scene: " + s.Scene + " " + state;
            if (s.LevelName.Length > 0) heading += " | " + s.LevelName;
            if (s.ViewRadius > 0) heading += " r=" + s.ViewRadius;
            if (minH == maxH) heading += " h=" + minH;
            Dictionary<long,string> overlay = new Dictionary<long,string>();
            Dictionary<string,string> entities = new Dictionary<string,string>();
            if (s.HasPlayer)
            {
                Overlay(overlay, s.PlayerX, s.PlayerY, "P");
                entities["P"] = Pos(s.PlayerX,s.PlayerY,s.PlayerZ) + DirChar(s.PlayerDir);
            }
            if (s.HasFork)
            {
                Overlay(overlay, s.ForkX, s.ForkY, "F");
                entities["F"] = Pos(s.ForkX,s.ForkY,s.ForkZ) + (s.ForkDetached ? " detached " + DirChar(s.ForkDir) : "");
            }
            foreach (NormSausage a in sausages)
            {
                string tag = session.Label(a.Id);
                Overlay(overlay, a.X0, a.Y0, tag);
                Overlay(overlay, a.X1, a.Y1, tag);
                entities[tag] = Pos(a.X0,a.Y0,a.Z) + (a.Orient == 'H' ? "R " : "D ")
                    + a.Top0[0] + a.Top1[0] + "/" + a.Bottom0[0] + a.Bottom1[0]
                    + (a.Speared ? " speared" : "") + (a.Pivot ? " pivot" : "")
                    + (a.Spectral ? " spectral" : "") + (a.Z < -2 ? " drowned" : "");
            }
            if (lost > 0) entities["lost"] = lost.ToString();
            foreach (string part in request.Split(' '))
            {
                int at;
                if ((part.StartsWith("x=") || part.StartsWith("y=")) && int.TryParse(part.Substring(2),out at))
                    return heading + Slice(s, part[0], at, sausages, session);
            }

            string[] cells = new string[(x1-x0+1)*(y1-y0+1)];
            StringBuilder layout = new StringBuilder(heading).AppendFormat("|{0},{1},{2},{3}|", x0,x1,y0,y1);
            int width = Math.Max(x0.ToString().Length,x1.ToString().Length);
            int n = 0;
            for (int y=y0; y<=y1; y++)
            for (int x=x0; x<=x1; x++)
            {
                long k = Key(x,y);
                ColumnInfo c;
                BlockOverlay block;
                bool ground = columns.TryGetValue(k,out c);
                bool movable = blocks.TryGetValue(k,out block);
                int h = c.HasTerrain ? c.SurfaceH : c.BarrierZ;
                string token = ground ? (c.HasBarrier ? "X" : c.Kind.ToString()) : ".";
                if (movable && (!ground || block.TopH >= h))
                {
                    token = BlockToken(block);
                    h = block.TopH;
                }
                if (minH != maxH && (ground || movable)) token += (movable ? "@" : "") + h;
                if (c.Hollow && !token.EndsWith("*")) token += "*";
                string entry;
                if (entries.TryGetValue(k,out entry)) token += "/" + entry;
                layout.Append(token).Append(' ');
                string label;
                if (overlay.TryGetValue(k,out label)) token += label;
                cells[n++] = token;
                width = Math.Max(width,token.Length);
            }
            int rowWidth = Math.Max(y0.ToString().Length,y1.ToString().Length);
            StringBuilder map = new StringBuilder("\n").Append(' ',rowWidth);
            for (int x=x0; x<=x1; x++) map.Append(' ').Append(x.ToString().PadLeft(width));
            n=0;
            for (int y=y0; y<=y1; y++)
            {
                map.Append('\n').Append(y.ToString().PadLeft(rowWidth));
                for (int x=x0; x<=x1; x++) map.Append(' ').Append(cells[n++].PadLeft(width));
            }
            layout.Append(details);
            map.Append(details);
            return session.Publish(heading,layout.ToString(),map.ToString(),entities,request,
                s.Scene == "level" && s.State == "idle");
        }

        static string Pos(int x,int y,int z) { return "(" + x + "," + y + "," + z + ")"; }

        // Keep only occupied heights. A tall shaft does not allocate a dense vertical grid.
        static string Slice(BoardSnapshot s, char axis, int at, List<NormSausage> sausages, MapSession session)
        {
            SortedDictionary<int,SortedDictionary<int,string>> rows = new SortedDictionary<int,SortedDictionary<int,string>>();
            Action<int,int,int,string> put = delegate(int x,int y,int h,string token)
            {
                if ((axis=='x' ? x : y) != at || !IsValidCoord(x,y,h)) return;
                int p = axis=='x' ? y : x;
                SortedDictionary<int,string> row;
                if (!rows.TryGetValue(-h,out row)) rows[-h] = row = new SortedDictionary<int,string>();
                string old;
                row[p] = row.TryGetValue(p,out old) ? old + "/" + token : token;
            };
            foreach (TileCell t in s.Tiles) put(t.X,t.Y,t.Kind=='X' ? t.Z : t.Z+1,t.Kind.ToString());
            foreach (BlockInfo block in s.Blocks)
                foreach (BlockCell t in block.Cells) put(t.X,t.Y,t.Z+1,"B"+t.Kind);
            if (s.HasPlayer) put(s.PlayerX,s.PlayerY,s.PlayerZ,"P");
            if (s.HasFork) put(s.ForkX,s.ForkY,s.ForkZ,"F");
            foreach (NormSausage a in sausages)
            {
                put(a.X0,a.Y0,a.Z,session.Label(a.Id));
                put(a.X1,a.Y1,a.Z,session.Label(a.Id));
            }
            StringBuilder sb = new StringBuilder("\nslice ").Append(axis).Append('=').Append(at);
            sb.Append(axis=='x' ? " (y:cell)" : " (x:cell)");
            foreach (KeyValuePair<int,SortedDictionary<int,string>> row in rows)
            {
                sb.Append("\nh=").Append(-row.Key);
                foreach (KeyValuePair<int,string> cell in row.Value)
                    sb.Append(' ').Append(cell.Key).Append(':').Append(cell.Value);
            }
            if (rows.Count == 0) sb.Append(" empty");
            return sb.ToString();
        }
    }

    internal static partial class GameObserver
    {
        static SausageInfo ReadSausage(object e, int x,int y,int z,int dir,int id,bool speared,bool spectral)
        {
            SausageInfo result = new SausageInfo(x,y,z,dir,(int)fRot.GetValue(e),
                (int)fCookData.GetValue(e),(int)fPivot.GetValue(e),speared,spectral);
            result.EntityId = id;
            return result;
        }

        // No map expansion or formatting in the input loop.
        internal static List<SausageInfo> CookingSample(object game)
        {
            List<SausageInfo> result = new List<SausageInfo>();
            object gs = fGameState.GetValue(game);
            if (gs == null || (bool)fOverworld.GetValue(gs)) return result;
            IList entities = fEntities.GetValue(gs) as IList;
            if (entities == null) return result;
            foreach (object e in entities)
            {
                if (e == null) continue;
                int type = Convert.ToInt32(fType.GetValue(e));
                if (type != 3 && type != 5) continue;
                int x,y,z;
                ReadCoord(fPos.GetValue(e),out x,out y,out z);
                if (z < -2) continue;
                result.Add(ReadSausage(e,x,y,z,Convert.ToInt32(fDir.GetValue(e)),(int)fId.GetValue(e),false,type==5));
            }
            return result;
        }
    }
}
