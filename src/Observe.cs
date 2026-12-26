using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace RollInput
{
    public struct TileCell
    {
        public int X, Y, Z;
        public char Kind; // '#', 'G', 'L', 'X'

        public TileCell(int x, int y, int z, char kind)
        {
            X = x; Y = y; Z = z; Kind = kind;
        }
    }

    public struct LadderInfo
    {
        public int X, Y, Z, Dir;

        public LadderInfo(int x, int y, int z, int dir)
        {
            X = x; Y = y; Z = z; Dir = dir;
        }
    }

    public struct SausageInfo
    {
        public int X, Y, Z, Dir, Pivot;
        public readonly string TopAtPos, TopAtEnd, BottomAtPos, BottomAtEnd;
        public int EntityId;
        public readonly bool Flipped;
        public bool Speared, Spectral;

        public SausageInfo(int x, int y, int z, int dir, int rot, int cookData, int pivot, bool speared, bool spectral)
        {
            X = x; Y = y; Z = z; Dir = dir; Pivot = pivot;
            EntityId = -1;
            Flipped = rot != 0;
            TopAtPos = ObserveFormatter.CookFaceName((cookData >> (rot == 0 ? 4 : 6)) & 3);
            TopAtEnd = ObserveFormatter.CookFaceName((cookData >> (rot == 0 ? 2 : 0)) & 3);
            BottomAtPos = ObserveFormatter.CookFaceName((cookData >> (rot == 0 ? 6 : 4)) & 3);
            BottomAtEnd = ObserveFormatter.CookFaceName((cookData >> (rot == 0 ? 0 : 2)) & 3);
            Speared = speared; Spectral = spectral;
        }
    }

    public struct BlockCell
    {
        public int X, Y, Z;
        public char Kind; // '#', 'G', 'L', '+'
        public int LadderDir; // 0..3 if Kind=='L', else 8

        public BlockCell(int x, int y, int z, char kind, int ladderDir)
        {
            X = x; Y = y; Z = z; Kind = kind; LadderDir = ladderDir;
        }
    }

    public sealed class BlockInfo
    {
        public readonly List<BlockCell> Cells = new List<BlockCell>();
    }

    public struct OverworldLevelInfo
    {
        public string Key;
        public string Name;
        public int EntryX, EntryY, EntryZ, EntryDir;
        public bool Completed;

        public OverworldLevelInfo(string key, string name, int entryX, int entryY, int entryZ, int entryDir, bool completed)
        {
            Key = key ?? "";
            Name = name ?? "";
            EntryX = entryX; EntryY = entryY; EntryZ = entryZ; EntryDir = entryDir;
            Completed = completed;
        }
    }

    public sealed class BoardSnapshot
    {
        public string Scene = "unknown";
        public string State = "idle";
        public string LevelName = "";
        public string LostReason = "";
        public string BriefingText = "";
        public int ViewRadius;

        public bool HasPlayer;
        public int PlayerX, PlayerY, PlayerZ, PlayerDir;

        public bool HasFork;
        public bool ForkDetached;
        public int ForkX, ForkY, ForkZ, ForkDir;

        public readonly List<TileCell> Tiles = new List<TileCell>();
        public readonly List<LadderInfo> Ladders = new List<LadderInfo>();
        public readonly List<SausageInfo> Sausages = new List<SausageInfo>();
        public readonly List<BlockInfo> Blocks = new List<BlockInfo>();
        public readonly List<OverworldLevelInfo> OverworldLevels = new List<OverworldLevelInfo>();
    }

    public static partial class ObserveFormatter
    {
        public const int DefaultOverworldRadius = 12;
        public const int MinOverworldRadius = 4;
        public const int MaxOverworldRadius = 64;

        public static int ParseObserveRadius(string raw, int defaultRadius)
        {
            int fallback = ClampRadius(defaultRadius);
            if (string.IsNullOrEmpty(raw)) return fallback;
            string[] tokens = raw.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i];
                if (tok.StartsWith("radius=", StringComparison.OrdinalIgnoreCase))
                {
                    int val;
                    if (int.TryParse(tok.Substring(7), out val) && val > 0)
                        return ClampRadius(val);
                }
            }
            return fallback;
        }

        public static int ClampRadius(int r)
        {
            if (r < MinOverworldRadius) return MinOverworldRadius;
            if (r > MaxOverworldRadius) return MaxOverworldRadius;
            return r;
        }

        public static char DirChar(int dir)
        {
            switch (dir)
            {
                case 0: return 'U';
                case 1: return 'D';
                case 2: return 'L';
                case 3: return 'R';
                default: return '?';
            }
        }

        public static void DirOffset(int dir, out int dx, out int dy)
        {
            // Matches DirectionUtil.coordrep: North(U)=(0,-1), South(D)=(0,+1), West(L)=(-1,0), East(R)=(+1,0)
            switch (dir)
            {
                case 0: dx = 0; dy = -1; break;
                case 1: dx = 0; dy = 1; break;
                case 2: dx = -1; dy = 0; break;
                case 3: dx = 1; dy = 0; break;
                default: dx = 0; dy = 0; break;
            }
        }

        public static string CookFaceName(int code)
        {
            switch (code & 3)
            {
                case 0: return "raw";
                case 1:
                case 2: return "cooked";
                default: return "burnt";
            }
        }

        struct ColumnInfo
        {
            public bool HasTerrain;
            public int SurfaceH;
            public char Kind;
            public bool HasBarrier;
            public int BarrierZ;
            public bool Hollow;
        }

        struct OverhangCell
        {
            public int X, Y;
            public string Label;
            public bool OverWater;
        }

        struct MergedLadder
        {
            public int X, Y, LowH, HighH, Dir;
        }

        struct NormSausage
        {
            public int X0, Y0, X1, Y1, Z;
            public char Orient;
            public int Id;
            public string Top0, Top1, Bottom0, Bottom1;
            public bool Speared, Pivot, Spectral;
        }

        struct MarkedLevel
        {
            public string Tag; // "E1" for in-view open, "" for done/outside
            public OverworldLevelInfo Info;
            public bool InView;
            public int Dist;
        }

        static bool InWindow(int x, int y, bool cropped, int winMinX, int winMaxX, int winMinY, int winMaxY)
        {
            if (!cropped) return true;
            return x >= winMinX && x <= winMaxX && y >= winMinY && y <= winMaxY;
        }

        static string CompassDir(int dx, int dy)
        {
            // Axes: R=x+1 (E), D=y+1 (S), U=y-1 (N), L=x-1 (W)
            if (dx == 0 && dy == 0) return "here";
            int ax = Math.Abs(dx);
            int ay = Math.Abs(dy);
            string ns = "";
            string ew = "";
            if (ay * 2 >= ax && dy != 0) ns = dy < 0 ? "N" : "S";
            if (ax * 2 >= ay && dx != 0) ew = dx > 0 ? "E" : "W";
            return ns + ew;
        }

        public static string Format(BoardSnapshot snap)
        {
            return Format(snap, null, "");
        }

        internal static string Format(BoardSnapshot snap, MapSession session, string request)
        {
            StringBuilder sb = new StringBuilder(512);
            string stateText = snap.State;
            if (snap.State == "lost" && !string.IsNullOrEmpty(snap.LostReason))
                stateText = "lost (" + snap.LostReason + ")";

            bool isOverworld = snap.Scene == "overworld";
            bool isGridScene = snap.Scene == "level" || isOverworld;
            if (!isGridScene || snap.State == "exiting")
            {
                sb.Append("scene: ").Append(snap.Scene).Append(" | state: ").Append(stateText);
                if (!string.IsNullOrEmpty(snap.LevelName))
                    sb.Append(" | level: ").Append(snap.LevelName);
                return sb.ToString();
            }

            bool cropped = isOverworld && snap.HasPlayer && IsValidCoord(snap.PlayerX, snap.PlayerY, snap.PlayerZ);
            int radius = snap.ViewRadius > 0 ? ClampRadius(snap.ViewRadius) : DefaultOverworldRadius;
            int winMinX = cropped ? (snap.PlayerX - radius) : int.MinValue;
            int winMaxX = cropped ? (snap.PlayerX + radius) : int.MaxValue;
            int winMinY = cropped ? (snap.PlayerY - radius) : int.MinValue;
            int winMaxY = cropped ? (snap.PlayerY + radius) : int.MaxValue;

            Dictionary<long, ColumnInfo> staticCols = new Dictionary<long, ColumnInfo>();
            Dictionary<long, List<TileCell>> staticLayers = new Dictionary<long, List<TileCell>>();
            bool hasBounds = false;
            int minX = 0, maxX = 0, minY = 0, maxY = 0;

            for (int i = 0; i < snap.Tiles.Count; i++)
            {
                TileCell t = snap.Tiles[i];
                if (!InWindow(t.X, t.Y, cropped, winMinX, winMaxX, winMinY, winMaxY)) continue;
                Expand(t.X, t.Y, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
                long key = Key(t.X, t.Y);
                ColumnInfo col;
                staticCols.TryGetValue(key, out col);
                if (t.Kind == 'X')
                {
                    if (!col.HasBarrier || t.Z > col.BarrierZ)
                    {
                        col.HasBarrier = true;
                        col.BarrierZ = t.Z;
                    }
                }
                else
                {
                    int surfaceH = t.Z + 1;
                    if (!col.HasTerrain || surfaceH > col.SurfaceH || (surfaceH == col.SurfaceH && Priority(t.Kind) > Priority(col.Kind)))
                    {
                        col.HasTerrain = true;
                        col.SurfaceH = surfaceH;
                        col.Kind = t.Kind;
                    }
                    List<TileCell> layerList;
                    if (!staticLayers.TryGetValue(key, out layerList))
                    {
                        layerList = new List<TileCell>(2);
                        staticLayers[key] = layerList;
                    }
                    layerList.Add(t);
                }
                staticCols[key] = col;
            }

            List<OverhangCell> overhangs = FindStaticOverhangs(staticLayers, staticCols);

            List<LadderInfo> visibleLadders = new List<LadderInfo>(snap.Ladders.Count);
            for (int i = 0; i < snap.Ladders.Count; i++)
            {
                LadderInfo l = snap.Ladders[i];
                if (!InWindow(l.X, l.Y, cropped, winMinX, winMaxX, winMinY, winMaxY)) continue;
                visibleLadders.Add(l);
                Expand(l.X, l.Y, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
            }

            List<SortedBlock> blocks = PrepareBlocks(snap.Blocks);
            Dictionary<long, BlockOverlay> blockMap = new Dictionary<long, BlockOverlay>();
            for (int i = 0; i < blocks.Count; i++)
            {
                SortedBlock sbk = blocks[i];
                int blockId = i + 1;
                foreach (KeyValuePair<long, BlockColSummary> kv in sbk.Cols)
                {
                    BlockColSummary bcs = kv.Value;
                    if (!InWindow(bcs.X, bcs.Y, cropped, winMinX, winMaxX, winMinY, winMaxY)) continue;
                    if (IsValidCoord(bcs.X, bcs.Y, bcs.MaxZ) && bcs.MaxZ >= -2)
                        Expand(bcs.X, bcs.Y, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
                    BlockOverlay ov;
                    if (!blockMap.TryGetValue(kv.Key, out ov))
                    {
                        ov.Count = 1;
                        ov.TopId = blockId;
                        ov.TopH = bcs.MaxZ + 1;
                    }
                    else
                    {
                        ov.Count++;
                        int h = bcs.MaxZ + 1;
                        if (h >= ov.TopH) { ov.TopH = h; ov.TopId = blockId; }
                    }
                    blockMap[kv.Key] = ov;
                }
            }

            if (snap.HasPlayer && IsValidCoord(snap.PlayerX, snap.PlayerY, snap.PlayerZ) && snap.PlayerZ >= -2)
                Expand(snap.PlayerX, snap.PlayerY, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
            if (snap.HasFork && IsValidCoord(snap.ForkX, snap.ForkY, snap.ForkZ) && snap.ForkZ >= -2
                && InWindow(snap.ForkX, snap.ForkY, cropped, winMinX, winMaxX, winMinY, winMaxY))
                Expand(snap.ForkX, snap.ForkY, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);

            List<NormSausage> sausages = new List<NormSausage>(snap.Sausages.Count);
            int lostSausages = 0;
            for (int i = 0; i < snap.Sausages.Count; i++)
            {
                SausageInfo s = snap.Sausages[i];
                if (!IsValidCoord(s.X, s.Y, s.Z))
                {
                    lostSausages++;
                    continue;
                }
                int dx, dy;
                DirOffset(s.Dir, out dx, out dy);
                int x0 = s.X, y0 = s.Y;
                int x1 = s.X + dx, y1 = s.Y + dy;
                if (cropped
                    && !InWindow(x0, y0, true, winMinX, winMaxX, winMinY, winMaxY)
                    && !InWindow(x1, y1, true, winMinX, winMaxX, winMinY, winMaxY))
                    continue;
                if (s.Z >= -2)
                {
                    if (InWindow(x0, y0, cropped, winMinX, winMaxX, winMinY, winMaxY))
                        Expand(x0, y0, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
                    if (InWindow(x1, y1, cropped, winMinX, winMaxX, winMinY, winMaxY))
                        Expand(x1, y1, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
                }

                char orient = (y0 == y1) ? 'H' : 'V';
                bool swap = (orient == 'H') ? (x1 < x0) : (y1 < y0);
                NormSausage ns;
                ns.Id = s.EntityId >= 0 ? s.EntityId : -i - 1;
                ns.X0 = swap ? x1 : x0;
                ns.Y0 = swap ? y1 : y0;
                ns.X1 = swap ? x0 : x1;
                ns.Y1 = swap ? y0 : y1;
                ns.Z = s.Z;
                ns.Orient = orient;
                ns.Top0 = swap ? s.TopAtEnd : s.TopAtPos;
                ns.Top1 = swap ? s.TopAtPos : s.TopAtEnd;
                ns.Bottom0 = swap ? s.BottomAtEnd : s.BottomAtPos;
                ns.Bottom1 = swap ? s.BottomAtPos : s.BottomAtEnd;
                ns.Speared = s.Speared;
                ns.Pivot = s.Pivot != 0;
                ns.Spectral = s.Spectral;
                sausages.Add(ns);
            }

            sausages.Sort(delegate(NormSausage a, NormSausage b)
            {
                int c = a.Y0.CompareTo(b.Y0);
                if (c != 0) return c;
                c = a.X0.CompareTo(b.X0);
                if (c != 0) return c;
                return b.Z.CompareTo(a.Z);
            });

            List<MarkedLevel> inViewLevels = new List<MarkedLevel>();
            List<MarkedLevel> outsideOpenLevels = new List<MarkedLevel>();
            Dictionary<long, string> entryMap = new Dictionary<long, string>();
            if (isOverworld && snap.OverworldLevels.Count > 0)
            {
                List<OverworldLevelInfo> sortedLevels = new List<OverworldLevelInfo>(snap.OverworldLevels);
                sortedLevels.Sort(delegate(OverworldLevelInfo a, OverworldLevelInfo b)
                {
                    int c = a.EntryY.CompareTo(b.EntryY);
                    if (c != 0) return c;
                    c = a.EntryX.CompareTo(b.EntryX);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Name, b.Name);
                });
                int openSeq = 0;
                for (int i = 0; i < sortedLevels.Count; i++)
                {
                    OverworldLevelInfo lv = sortedLevels[i];
                    if (!IsValidCoord(lv.EntryX, lv.EntryY, lv.EntryZ)) continue;
                    bool inView = InWindow(lv.EntryX, lv.EntryY, cropped, winMinX, winMaxX, winMinY, winMaxY);
                    int dist = snap.HasPlayer ? (Math.Abs(lv.EntryX - snap.PlayerX) + Math.Abs(lv.EntryY - snap.PlayerY)) : 0;
                    MarkedLevel ml;
                    ml.Info = lv;
                    ml.InView = inView;
                    ml.Dist = dist;
                    ml.Tag = "";
                    if (inView)
                    {
                        if (!lv.Completed)
                        {
                            openSeq++;
                            ml.Tag = "E" + openSeq;
                            long ek = Key(lv.EntryX, lv.EntryY);
                            if (!entryMap.ContainsKey(ek)) entryMap[ek] = ml.Tag;
                            Expand(lv.EntryX, lv.EntryY, ref hasBounds, ref minX, ref maxX, ref minY, ref maxY);
                        }
                        inViewLevels.Add(ml);
                    }
                    else if (!lv.Completed)
                    {
                        outsideOpenLevels.Add(ml);
                    }
                }
                outsideOpenLevels.Sort(delegate(MarkedLevel a, MarkedLevel b)
                {
                    int c = a.Dist.CompareTo(b.Dist);
                    if (c != 0) return c;
                    c = a.Info.EntryY.CompareTo(b.Info.EntryY);
                    if (c != 0) return c;
                    c = a.Info.EntryX.CompareTo(b.Info.EntryX);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Info.Name, b.Info.Name);
                });
            }

            if (!hasBounds)
            {
                sb.Append("scene: ").Append(snap.Scene).Append(" | state: ").Append(stateText);
                if (!string.IsNullOrEmpty(snap.LevelName))
                    sb.Append(" | level: ").Append(snap.LevelName);
                sb.Append(" | empty");
                return sb.ToString();
            }

            bool hasH = false;
            int minH = 0, maxH = 0;
            int maxCellTokenLen = 1;
            foreach (KeyValuePair<long, ColumnInfo> kv in staticCols)
            {
                ColumnInfo col = kv.Value;
                int h = col.HasTerrain ? col.SurfaceH : col.BarrierZ;
                if (!hasH) { hasH = true; minH = maxH = h; }
                else { if (h < minH) minH = h; if (h > maxH) maxH = h; }
                if (col.Hollow && maxCellTokenLen < 2) maxCellTokenLen = 2;
            }
            foreach (KeyValuePair<long, BlockOverlay> kv in blockMap)
            {
                BlockOverlay ov = kv.Value;
                int h = ov.TopH;
                ColumnInfo sc;
                if (staticCols.TryGetValue(kv.Key, out sc))
                {
                    int sh = sc.HasTerrain ? sc.SurfaceH : sc.BarrierZ;
                    if (sh > h) h = sh;
                }
                if (!hasH) { hasH = true; minH = maxH = h; }
                else { if (h < minH) minH = h; if (h > maxH) maxH = h; }
                string tok = BlockToken(ov);
                if (tok.Length > maxCellTokenLen) maxCellTokenLen = tok.Length;
            }
            foreach (KeyValuePair<long, string> kv in entryMap)
            {
                ColumnInfo sc;
                bool hollow = staticCols.TryGetValue(kv.Key, out sc) && sc.Hollow;
                int len = kv.Value.Length + (hollow ? 1 : 0);
                if (len > maxCellTokenLen) maxCellTokenLen = len;
            }

            sb.Append("scene: ").Append(snap.Scene).Append(" | state: ").Append(stateText);
            if (!string.IsNullOrEmpty(snap.LevelName))
                sb.Append(" | level: ").Append(snap.LevelName);
            sb.Append(" | view: x=").Append(minX).Append("..").Append(maxX)
              .Append(", y=").Append(minY).Append("..").Append(maxY);
            if (cropped)
                sb.Append(" (r=").Append(radius).Append(')');
            sb.Append(" | axes: R=x+1 D=y+1");
            if (hasH)
            {
                if (minH == maxH) sb.Append(" | h_base: ").Append(minH);
                else sb.Append(" | h_range: ").Append(minH).Append("..").Append(maxH);
            }

            long gridW = (long)maxX - minX + 1;
            long gridH = (long)maxY - minY + 1;
            if (gridW <= 0 || gridH <= 0 || gridW * gridH > 40000)
            {
                sb.Append("\n\nerror: grid bounds too large (").Append(gridW).Append('x').Append(gridH).Append(')');
                return sb.ToString();
            }

            if (session != null)
            {
                StringBuilder details = new StringBuilder();
                foreach (MergedLadder l in MergeLadders(visibleLadders))
                    details.AppendFormat("\nL({0},{1}) h={2}..{3} {4}", l.X, l.Y, l.LowH, l.HighH, DirChar(l.Dir));
                if (!string.IsNullOrEmpty(snap.BriefingText)) details.Append("\nbriefing: ").Append(snap.BriefingText);
                AppendOverhangs(details, overhangs);
                AppendBlocks(details, blocks, staticCols);
                AppendOverworldLevels(details, inViewLevels, outsideOpenLevels, snap.HasPlayer, snap.PlayerX, snap.PlayerY);
                return Compact(snap, session, request, stateText, minX, maxX, minY, maxY,
                    minH, maxH, staticCols, blockMap, entryMap, sausages, lostSausages, details.ToString());
            }

            int rowW = Math.Max(minY.ToString().Length, maxY.ToString().Length);
            int colW = Math.Max(maxCellTokenLen, Math.Max(minX.ToString().Length, maxX.ToString().Length));
            if (hasH)
                colW = Math.Max(colW, Math.Max(minH.ToString().Length, maxH.ToString().Length));

            sb.Append("\n\ngrid (terrain):\n");
            AppendXHeader(sb, rowW, colW, minX, maxX);
            for (int y = minY; y <= maxY; y++)
            {
                sb.Append("  ").Append(y.ToString().PadLeft(rowW)).Append(':');
                for (int x = minX; x <= maxX; x++)
                {
                    long k = Key(x, y);
                    string tok = ".";
                    string etag;
                    BlockOverlay ov;
                    ColumnInfo col;
                    if (entryMap.TryGetValue(k, out etag))
                    {
                        bool hollow = staticCols.TryGetValue(k, out col) && col.Hollow;
                        tok = hollow ? (etag + "*") : etag;
                    }
                    else if (blockMap.TryGetValue(k, out ov))
                        tok = BlockToken(ov);
                    else if (staticCols.TryGetValue(k, out col))
                    {
                        char baseCh = col.HasBarrier ? 'X' : col.Kind;
                        tok = col.Hollow ? (baseCh + "*") : baseCh.ToString();
                    }
                    sb.Append(' ').Append(tok.PadLeft(colW));
                }
                sb.Append('\n');
            }

            if (hasH && minH != maxH)
            {
                sb.Append("\ngrid (height):\n");
                AppendXHeader(sb, rowW, colW, minX, maxX);
                for (int y = minY; y <= maxY; y++)
                {
                    sb.Append("  ").Append(y.ToString().PadLeft(rowW)).Append(':');
                    for (int x = minX; x <= maxX; x++)
                    {
                        long k = Key(x, y);
                        string cell = ".";
                        bool hasVal = false;
                        int val = 0;
                        ColumnInfo col;
                        if (staticCols.TryGetValue(k, out col))
                        {
                            hasVal = true;
                            val = col.HasTerrain ? col.SurfaceH : col.BarrierZ;
                        }
                        BlockOverlay ov;
                        if (blockMap.TryGetValue(k, out ov))
                        {
                            if (!hasVal || ov.TopH > val) { hasVal = true; val = ov.TopH; }
                        }
                        if (hasVal) cell = val.ToString();
                        sb.Append(' ').Append(cell.PadLeft(colW));
                    }
                    sb.Append('\n');
                }
            }

            sb.Append("\nentities:");
            if (snap.HasPlayer)
            {
                sb.Append("\n  player:  (").Append(snap.PlayerX).Append(',').Append(snap.PlayerY)
                  .Append(") h=").Append(snap.PlayerZ)
                  .Append(" facing=").Append(DirChar(snap.PlayerDir));
            }
            if (snap.HasFork)
            {
                sb.Append("\n  fork:    (").Append(snap.ForkX).Append(',').Append(snap.ForkY)
                  .Append(") h=").Append(snap.ForkZ);
                if (snap.ForkDetached)
                    sb.Append(" detached facing=").Append(DirChar(snap.ForkDir));
                long fk = Key(snap.ForkX, snap.ForkY);
                BlockOverlay bov;
                ColumnInfo under;
                if (blockMap.TryGetValue(fk, out bov))
                {
                    sb.Append(" (over ").Append(BlockToken(bov));
                    if (bov.TopH != snap.ForkZ) sb.Append(" h=").Append(bov.TopH);
                    sb.Append(')');
                }
                else if (staticCols.TryGetValue(fk, out under))
                {
                    char kind = under.HasBarrier ? 'X' : under.Kind;
                    int uh = under.HasTerrain ? under.SurfaceH : under.BarrierZ;
                    sb.Append(" (over ").Append(kind);
                    if (uh != snap.ForkZ) sb.Append(" h=").Append(uh);
                    sb.Append(')');
                }
                else
                {
                    sb.Append(" (over .)");
                }
            }

            for (int i = 0; i < sausages.Count; i++)
            {
                NormSausage s = sausages[i];
                sb.Append("\n  sausage: (").Append(s.X0).Append(',').Append(s.Y0)
                  .Append(")-(").Append(s.X1).Append(',').Append(s.Y1)
                  .Append(") h=").Append(s.Z)
                  .Append(" orient=").Append(s.Orient)
                  .Append(" top=[").Append(s.Top0).Append(", ").Append(s.Top1).Append(']');
                if (s.Z < -2) sb.Append(" [drowned]");
                if (s.Speared) sb.Append(" [speared]");
                if (s.Pivot) sb.Append(" [pivot]");
                if (s.Spectral) sb.Append(" [spectral]");
                sb.Append(" bottom=[").Append(s.Bottom0).Append(", ").Append(s.Bottom1).Append(']');
            }
            for (int i = 0; i < lostSausages; i++)
                sb.Append("\n  sausage: [lost]");

            List<MergedLadder> ladders = MergeLadders(visibleLadders);
            for (int i = 0; i < ladders.Count; i++)
            {
                MergedLadder l = ladders[i];
                sb.Append("\n  ladder:  (").Append(l.X).Append(',').Append(l.Y)
                  .Append(") h=").Append(l.LowH).Append("..").Append(l.HighH)
                  .Append(" facing=").Append(DirChar(l.Dir));
            }

            if (!string.IsNullOrEmpty(snap.BriefingText))
                sb.Append("\n\nbriefing: ").Append(snap.BriefingText);

            AppendOverhangs(sb, overhangs);
            AppendBlocks(sb, blocks, staticCols);
            AppendOverworldLevels(sb, inViewLevels, outsideOpenLevels, snap.HasPlayer, snap.PlayerX, snap.PlayerY);

            return sb.ToString();
        }

        static void AppendOverworldLevels(
            StringBuilder sb,
            List<MarkedLevel> inViewLevels,
            List<MarkedLevel> outsideOpenLevels,
            bool hasPlayer,
            int px,
            int py)
        {
            if (inViewLevels.Count > 0)
            {
                sb.Append("\n\nlevels:");
                for (int i = 0; i < inViewLevels.Count; i++)
                {
                    MarkedLevel ml = inViewLevels[i];
                    if (ml.Info.Completed) continue;
                    string label = string.IsNullOrEmpty(ml.Info.Name) ? ml.Info.Key : ml.Info.Name;
                    sb.Append("\n  ").Append(ml.Tag).Append(": ").Append(label)
                      .Append(" @ (").Append(ml.Info.EntryX).Append(',').Append(ml.Info.EntryY)
                      .Append(") h=").Append(ml.Info.EntryZ)
                      .Append(" facing=").Append(DirChar(ml.Info.EntryDir))
                      .Append(" [open]");
                }
                for (int i = 0; i < inViewLevels.Count; i++)
                {
                    MarkedLevel ml = inViewLevels[i];
                    if (!ml.Info.Completed) continue;
                    string label = string.IsNullOrEmpty(ml.Info.Name) ? ml.Info.Key : ml.Info.Name;
                    sb.Append("\n  done: ").Append(label)
                      .Append(" @ (").Append(ml.Info.EntryX).Append(',').Append(ml.Info.EntryY)
                      .Append(") h=").Append(ml.Info.EntryZ)
                      .Append(" facing=").Append(DirChar(ml.Info.EntryDir))
                      .Append(" [done]");
                }
            }
            if (outsideOpenLevels.Count > 0)
            {
                sb.Append("\n\nnearby_open (outside view):");
                int limit = Math.Min(5, outsideOpenLevels.Count);
                for (int i = 0; i < limit; i++)
                {
                    MarkedLevel ml = outsideOpenLevels[i];
                    string label = string.IsNullOrEmpty(ml.Info.Name) ? ml.Info.Key : ml.Info.Name;
                    sb.Append("\n  ").Append(label)
                      .Append(" @ (").Append(ml.Info.EntryX).Append(',').Append(ml.Info.EntryY)
                      .Append(") h=").Append(ml.Info.EntryZ)
                      .Append(" facing=").Append(DirChar(ml.Info.EntryDir));
                    if (hasPlayer)
                    {
                        string dir = CompassDir(ml.Info.EntryX - px, ml.Info.EntryY - py);
                        sb.Append(" [").Append(dir).Append(", dist=").Append(ml.Dist).Append(']');
                    }
                }
                if (outsideOpenLevels.Count > limit)
                    sb.Append("\n  ... and ").Append(outsideOpenLevels.Count - limit).Append(" more open levels outside view");
            }
        }

        struct SolidSlab
        {
            public int LowH, HighH;
            public char TopKind;
        }

        static List<OverhangCell> FindStaticOverhangs(Dictionary<long, List<TileCell>> layers, Dictionary<long, ColumnInfo> staticCols)
        {
            List<OverhangCell> result = new List<OverhangCell>();
            bool hasMinZ = false;
            int minStaticZ = 0;
            foreach (KeyValuePair<long, List<TileCell>> kv in layers)
            {
                List<TileCell> raw = kv.Value;
                for (int i = 0; i < raw.Count; i++)
                {
                    if (!hasMinZ || raw[i].Z < minStaticZ) { hasMinZ = true; minStaticZ = raw[i].Z; }
                }
            }
            foreach (KeyValuePair<long, List<TileCell>> kv in layers)
            {
                List<TileCell> raw = kv.Value;
                if (raw.Count == 0) continue;
                raw.Sort(delegate(TileCell a, TileCell b)
                {
                    int c = a.Z.CompareTo(b.Z);
                    if (c != 0) return c;
                    return Priority(a.Kind).CompareTo(Priority(b.Kind));
                });

                List<SolidSlab> slabs = new List<SolidSlab>(2);
                for (int i = 0; i < raw.Count; i++)
                {
                    TileCell t = raw[i];
                    int low = t.Z;
                    int high = t.Z + 1;
                    if (slabs.Count > 0)
                    {
                        SolidSlab prev = slabs[slabs.Count - 1];
                        if (low <= prev.HighH)
                        {
                            if (high > prev.HighH)
                            {
                                prev.HighH = high;
                                prev.TopKind = t.Kind;
                            }
                            else if (high == prev.HighH && Priority(t.Kind) > Priority(prev.TopKind))
                            {
                                prev.TopKind = t.Kind;
                            }
                            slabs[slabs.Count - 1] = prev;
                            continue;
                        }
                    }
                    SolidSlab ns;
                    ns.LowH = low; ns.HighH = high; ns.TopKind = t.Kind;
                    slabs.Add(ns);
                }

                bool floating = hasMinZ && slabs[0].LowH >= minStaticZ + 2;
                bool hasGap = slabs.Count >= 2;
                if (!hasGap && !floating) continue;

                ColumnInfo col = staticCols[kv.Key];
                col.Hollow = true;
                staticCols[kv.Key] = col;

                StringBuilder lb = new StringBuilder(24);
                for (int i = 0; i < slabs.Count; i++)
                {
                    if (i > 0) lb.Append('/');
                    SolidSlab s = slabs[i];
                    lb.Append(s.LowH).Append("..").Append(s.HighH);
                    if (s.TopKind == 'G') lb.Append("[bbq]");
                    else if (s.TopKind == 'L') lb.Append("[ladder]");
                }
                OverhangCell oh;
                oh.X = raw[0].X;
                oh.Y = raw[0].Y;
                oh.Label = lb.ToString();
                oh.OverWater = floating;
                result.Add(oh);
            }

            result.Sort(delegate(OverhangCell a, OverhangCell b)
            {
                int c = a.Y.CompareTo(b.Y);
                if (c != 0) return c;
                return a.X.CompareTo(b.X);
            });
            return result;
        }

        static void AppendOverhangs(StringBuilder sb, List<OverhangCell> overhangs)
        {
            if (overhangs.Count == 0) return;
            sb.Append("\n\noverhangs:");
            int minX = overhangs[0].X, maxX = overhangs[0].X;
            int minY = overhangs[0].Y, maxY = overhangs[0].Y;
            for (int i = 1; i < overhangs.Count; i++)
            {
                if (overhangs[i].X < minX) minX = overhangs[i].X;
                if (overhangs[i].X > maxX) maxX = overhangs[i].X;
                if (overhangs[i].Y < minY) minY = overhangs[i].Y;
                if (overhangs[i].Y > maxY) maxY = overhangs[i].Y;
            }
            long area = (long)(maxX - minX + 1) * (maxY - minY + 1);
            if (overhangs.Count > 6 && maxY > minY && area <= 100)
            {
                Dictionary<long, string> map = new Dictionary<long, string>(overhangs.Count);
                int cw = Math.Max(minX.ToString().Length, maxX.ToString().Length);
                for (int i = 0; i < overhangs.Count; i++)
                {
                    string lbl = overhangs[i].OverWater ? (overhangs[i].Label + "[air]") : overhangs[i].Label;
                    map[Key(overhangs[i].X, overhangs[i].Y)] = lbl;
                    if (lbl.Length > cw) cw = lbl.Length;
                }
                int rw = Math.Max(minY.ToString().Length, maxY.ToString().Length);
                sb.Append('\n').Append("   ").Append(' ', rw);
                for (int x = minX; x <= maxX; x++)
                    sb.Append(' ').Append(x.ToString().PadLeft(cw));
                for (int y = minY; y <= maxY; y++)
                {
                    sb.Append("\n  ").Append(y.ToString().PadLeft(rw)).Append(':');
                    for (int x = minX; x <= maxX; x++)
                    {
                        string val;
                        if (!map.TryGetValue(Key(x, y), out val)) val = ".";
                        sb.Append(' ').Append(val.PadLeft(cw));
                    }
                }
                return;
            }
            for (int i = 0; i < overhangs.Count; i++)
            {
                OverhangCell oh = overhangs[i];
                sb.Append("\n  (").Append(oh.X).Append(',').Append(oh.Y).Append(") h=").Append(oh.Label);
                if (oh.OverWater) sb.Append(" (over .)");
            }
        }

        struct BlockOverlay
        {
            public int Count;
            public int TopId;
            public int TopH;
        }

        struct BlockColSeg
        {
            public int X, Y, LowH, HighH;
            public char Kind;
            public int LadderDir;
        }

        struct BlockColSummary
        {
            public int X, Y, MinZ, MaxZ;
            public string Label;
        }

        sealed class SortedBlock
        {
            public int MinX, MaxX, MinY, MaxY, MinZ, MaxZ;
            public readonly Dictionary<long, BlockColSummary> Cols = new Dictionary<long, BlockColSummary>();
            public readonly List<BlockColSummary> OrderedCols = new List<BlockColSummary>();
        }

        static string BlockToken(BlockOverlay ov)
        {
            return ov.Count > 1 ? ("B" + ov.TopId + "*") : ("B" + ov.TopId);
        }

        static List<SortedBlock> PrepareBlocks(List<BlockInfo> raw)
        {
            List<SortedBlock> result = new List<SortedBlock>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                List<BlockCell> cells = raw[i].Cells;
                if (cells.Count == 0) continue;
                List<BlockCell> sorted = new List<BlockCell>(cells);
                sorted.Sort(delegate(BlockCell a, BlockCell b)
                {
                    int c = a.Y.CompareTo(b.Y);
                    if (c != 0) return c;
                    c = a.X.CompareTo(b.X);
                    if (c != 0) return c;
                    return a.Z.CompareTo(b.Z);
                });

                List<BlockColSeg> segs = new List<BlockColSeg>();
                for (int j = 0; j < sorted.Count; j++)
                {
                    BlockCell bc = sorted[j];
                    int low = bc.Z;
                    int high = bc.Z + 1;
                    if (segs.Count > 0)
                    {
                        BlockColSeg prev = segs[segs.Count - 1];
                        if (prev.X == bc.X && prev.Y == bc.Y && prev.Kind == bc.Kind
                            && prev.LadderDir == bc.LadderDir && low <= prev.HighH)
                        {
                            if (high > prev.HighH) prev.HighH = high;
                            segs[segs.Count - 1] = prev;
                            continue;
                        }
                    }
                    BlockColSeg seg;
                    seg.X = bc.X; seg.Y = bc.Y; seg.LowH = low; seg.HighH = high;
                    seg.Kind = bc.Kind; seg.LadderDir = bc.LadderDir;
                    segs.Add(seg);
                }

                SortedBlock sbk = new SortedBlock();
                bool first = true;
                int idx = 0;
                while (idx < segs.Count)
                {
                    int cx = segs[idx].X;
                    int cy = segs[idx].Y;
                    int cMinZ = segs[idx].LowH;
                    int cMaxZ = segs[idx].HighH - 1;
                    StringBuilder lb = new StringBuilder(24);
                    while (idx < segs.Count && segs[idx].X == cx && segs[idx].Y == cy)
                    {
                        if (lb.Length > 0) lb.Append('/');
                        BlockColSeg s = segs[idx];
                        if (s.LowH < cMinZ) cMinZ = s.LowH;
                        if (s.HighH - 1 > cMaxZ) cMaxZ = s.HighH - 1;
                        lb.Append(s.LowH).Append("..").Append(s.HighH);
                        if (s.Kind == 'L') lb.Append("[ladder=").Append(DirChar(s.LadderDir)).Append(']');
                        else if (s.Kind == 'G') lb.Append("[bbq]");
                        else if (s.Kind == '+') lb.Append("[+]");
                        idx++;
                    }
                    BlockColSummary bcs;
                    bcs.X = cx; bcs.Y = cy; bcs.MinZ = cMinZ; bcs.MaxZ = cMaxZ; bcs.Label = lb.ToString();
                    sbk.Cols[Key(cx, cy)] = bcs;
                    sbk.OrderedCols.Add(bcs);
                    if (first)
                    {
                        first = false;
                        sbk.MinX = sbk.MaxX = cx;
                        sbk.MinY = sbk.MaxY = cy;
                        sbk.MinZ = cMinZ;
                        sbk.MaxZ = cMaxZ;
                    }
                    else
                    {
                        if (cx < sbk.MinX) sbk.MinX = cx;
                        if (cx > sbk.MaxX) sbk.MaxX = cx;
                        if (cy < sbk.MinY) sbk.MinY = cy;
                        if (cy > sbk.MaxY) sbk.MaxY = cy;
                        if (cMinZ < sbk.MinZ) sbk.MinZ = cMinZ;
                        if (cMaxZ > sbk.MaxZ) sbk.MaxZ = cMaxZ;
                    }
                }
                result.Add(sbk);
            }

            result.Sort(delegate(SortedBlock a, SortedBlock b)
            {
                int c = a.MinY.CompareTo(b.MinY);
                if (c != 0) return c;
                c = a.MinX.CompareTo(b.MinX);
                if (c != 0) return c;
                c = a.MinZ.CompareTo(b.MinZ);
                if (c != 0) return c;
                return a.MaxZ.CompareTo(b.MaxZ);
            });
            return result;
        }

        static string FormatStaticCell(ColumnInfo sc)
        {
            char k = sc.HasBarrier ? 'X' : sc.Kind;
            int h = sc.HasTerrain ? sc.SurfaceH : sc.BarrierZ;
            return (sc.Hollow ? (k + "*") : k.ToString()) + " h=" + h;
        }

        static string DescribeUnderBlock(SortedBlock sbk, Dictionary<long, ColumnInfo> staticCols)
        {
            int waterCount = 0;
            bool sameStatic = true;
            bool hasStatic = false;
            string firstDesc = "";
            for (int i = 0; i < sbk.OrderedCols.Count; i++)
            {
                BlockColSummary c = sbk.OrderedCols[i];
                ColumnInfo sc;
                if (!staticCols.TryGetValue(Key(c.X, c.Y), out sc))
                {
                    waterCount++;
                }
                else
                {
                    string desc = FormatStaticCell(sc);
                    if (!hasStatic) { hasStatic = true; firstDesc = desc; }
                    else if (desc != firstDesc) sameStatic = false;
                }
            }
            if (waterCount == sbk.OrderedCols.Count) return "over .";
            if (waterCount == 0 && sameStatic) return "over " + firstDesc;
            return "over mixed";
        }

        static void AppendBlocks(StringBuilder sb, List<SortedBlock> blocks, Dictionary<long, ColumnInfo> staticCols)
        {
            if (blocks.Count == 0) return;
            sb.Append("\n\nblocks:");
            for (int i = 0; i < blocks.Count; i++)
            {
                SortedBlock b = blocks[i];
                int id = i + 1;
                string under = DescribeUnderBlock(b, staticCols);
                bool isMixed = under == "over mixed";
                bool multiRowGrid = (b.MaxY > b.MinY) && (b.OrderedCols.Count >= 3);
                if (!multiRowGrid)
                {
                    sb.Append("\n  block#").Append(id).Append(" (").Append(under).Append("): ");
                    for (int j = 0; j < b.OrderedCols.Count; j++)
                    {
                        if (j > 0) sb.Append(", ");
                        BlockColSummary c = b.OrderedCols[j];
                        sb.Append('(').Append(c.X).Append(',').Append(c.Y).Append(") h=").Append(c.Label);
                        if (isMixed)
                        {
                            ColumnInfo sc;
                            if (staticCols.TryGetValue(Key(c.X, c.Y), out sc))
                                sb.Append(" (over ").Append(FormatStaticCell(sc)).Append(')');
                            else
                                sb.Append(" (over .)");
                        }
                    }
                }
                else
                {
                    sb.Append("\n  block#").Append(id)
                      .Append(" (x=").Append(b.MinX).Append("..").Append(b.MaxX)
                      .Append(", y=").Append(b.MinY).Append("..").Append(b.MaxY)
                      .Append(", ").Append(under).Append("):\n");
                    int rw = Math.Max(b.MinY.ToString().Length, b.MaxY.ToString().Length);
                    int cw = Math.Max(b.MinX.ToString().Length, b.MaxX.ToString().Length);
                    for (int j = 0; j < b.OrderedCols.Count; j++)
                        if (b.OrderedCols[j].Label.Length > cw) cw = b.OrderedCols[j].Label.Length;
                    sb.Append("     ").Append(' ', rw);
                    for (int x = b.MinX; x <= b.MaxX; x++)
                        sb.Append(' ').Append(x.ToString().PadLeft(cw));
                    sb.Append('\n');
                    for (int y = b.MinY; y <= b.MaxY; y++)
                    {
                        sb.Append("    ").Append(y.ToString().PadLeft(rw)).Append(':');
                        for (int x = b.MinX; x <= b.MaxX; x++)
                        {
                            BlockColSummary c;
                            string cell = b.Cols.TryGetValue(Key(x, y), out c) ? c.Label : ".";
                            sb.Append(' ').Append(cell.PadLeft(cw));
                        }
                        if (y < b.MaxY) sb.Append('\n');
                    }
                    if (isMixed)
                    {
                        sb.Append("\n    under: ");
                        int listed = 0;
                        int waterCount = 0;
                        for (int j = 0; j < b.OrderedCols.Count; j++)
                        {
                            BlockColSummary c = b.OrderedCols[j];
                            ColumnInfo sc;
                            if (staticCols.TryGetValue(Key(c.X, c.Y), out sc))
                            {
                                if (listed > 0) sb.Append(", ");
                                sb.Append('(').Append(c.X).Append(',').Append(c.Y).Append(")=").Append(FormatStaticCell(sc));
                                listed++;
                            }
                            else
                            {
                                waterCount++;
                            }
                        }
                        if (waterCount > 0)
                            sb.Append(listed > 0 ? " (rest .)" : ".");
                    }
                }
            }
        }

        static List<MergedLadder> MergeLadders(List<LadderInfo> raw)
        {
            List<MergedLadder> result = new List<MergedLadder>();
            if (raw.Count == 0) return result;
            List<LadderInfo> sorted = new List<LadderInfo>(raw);
            sorted.Sort(delegate(LadderInfo a, LadderInfo b)
            {
                int c = a.Y.CompareTo(b.Y);
                if (c != 0) return c;
                c = a.X.CompareTo(b.X);
                if (c != 0) return c;
                c = a.Dir.CompareTo(b.Dir);
                if (c != 0) return c;
                return a.Z.CompareTo(b.Z);
            });
            for (int i = 0; i < sorted.Count; i++)
            {
                LadderInfo cur = sorted[i];
                int low = cur.Z;
                int high = cur.Z + 1;
                if (result.Count > 0)
                {
                    MergedLadder prev = result[result.Count - 1];
                    if (prev.X == cur.X && prev.Y == cur.Y && prev.Dir == cur.Dir && low <= prev.HighH)
                    {
                        if (high > prev.HighH) prev.HighH = high;
                        result[result.Count - 1] = prev;
                        continue;
                    }
                }
                MergedLadder ml;
                ml.X = cur.X; ml.Y = cur.Y; ml.LowH = low; ml.HighH = high; ml.Dir = cur.Dir;
                result.Add(ml);
            }
            return result;
        }

        static void AppendXHeader(StringBuilder sb, int rowW, int colW, int minX, int maxX)
        {
            sb.Append("   ").Append(' ', rowW);
            for (int x = minX; x <= maxX; x++)
                sb.Append(' ').Append(x.ToString().PadLeft(colW));
            sb.Append('\n');
        }

        static int Priority(char kind)
        {
            if (kind == 'L') return 3;
            if (kind == 'G') return 2;
            return 1;
        }

        static bool IsValidCoord(int x, int y, int z)
        {
            return x > -100000 && x < 100000 && y > -100000 && y < 100000 && z > -100000 && z < 100000;
        }

        static long Key(int x, int y)
        {
            return ((long)x << 32) ^ (uint)y;
        }

        static void Expand(int x, int y, ref bool hasBounds, ref int minX, ref int maxX, ref int minY, ref int maxY)
        {
            if (!hasBounds)
            {
                hasBounds = true;
                minX = maxX = x;
                minY = maxY = y;
            }
            else
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }

    internal struct GameStatus
    {
        public bool Valid;
        public bool Overworld;
        public bool Paused;
        public bool Moving;
        public bool Lost;
        public string LostReason;
        public bool Won;
        public bool Exiting;
        public bool Transitioning;
        public bool EndingSequence;
        public int UndoCount;
        public bool NoMoreUndo;
    }

    internal static partial class GameObserver
    {
        const BindingFlags AnyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static bool initialized;
        static FieldInfo fGameState, fEscMenu, fLost, fExitSeq, fCurLevel, fLoadedLevel, fLeaving, fLevelNameText;
        static FieldInfo fShowingBriefing, fBriefingText;
        static PropertyInfo pTextMeshText;
        static FieldInfo fUndoStates, fNoMoreUndo, fEndingSeq;
        static MethodInfo mDoUndo, mDoRestart;
        static FieldInfo fOverworld, fDisplayName, fWon, fLostReason, fMovements, fEntities, fPlayer, fFork, fMetaGame;
        static FieldInfo fSausageLost, fPushesToTry, fPushTargetLevel, fLevelCompleted, fIslandIndex;
        static FieldInfo fPos, fType, fId, fDir, fStuckTo, fRot, fCookData, fPivot, fDat, fMask;
        static MethodInfo mDecoration;
        static FieldInfo fCoordX, fCoordY, fCoordZ;
        static FieldInfo fMaskGrid, fMaskOffset, fIslandMasks, fMetaIslands, fMetaPlayerPositions;
        static MethodInfo mDictGetItem;

        static void Init(object game, object gs)
        {
            if (initialized) return;
            Type gt = game.GetType();
            fGameState = gt.GetField("gamestate", AnyMember);
            fEscMenu = gt.GetField("escmenu", AnyMember);
            fLost = gt.GetField("lost", AnyMember);
            fExitSeq = gt.GetField("exitSequence", AnyMember);
            fCurLevel = gt.GetField("curlevel", AnyMember);
            fLoadedLevel = gt.GetField("loadedLevelName", AnyMember);
            fLeaving = gt.GetField("leaving", AnyMember);
            fLevelNameText = gt.GetField("levelNameText", AnyMember);
            fShowingBriefing = gt.GetField("showingbriefing", AnyMember);
            fBriefingText = gt.GetField("briefingtext", AnyMember);
            if (fLevelNameText != null)
                pTextMeshText = fLevelNameText.FieldType.GetProperty("text", AnyMember);
            else if (fBriefingText != null)
                pTextMeshText = fBriefingText.FieldType.GetProperty("text", AnyMember);
            fUndoStates = gt.GetField("undostates", AnyMember);
            fNoMoreUndo = gt.GetField("nomoreundo", AnyMember);
            fEndingSeq = gt.GetField("endingsequence", AnyMember);
            mDoUndo = gt.GetMethod("DoUndo", AnyMember, null, Type.EmptyTypes, null);
            mDoRestart = gt.GetMethod("DoRestart", AnyMember, null, Type.EmptyTypes, null);

            if (gs != null)
            {
                Type gst = gs.GetType();
                fOverworld = gst.GetField("overworld", AnyMember);
                fDisplayName = gst.GetField("displayname", AnyMember);
                fWon = gst.GetField("won", AnyMember);
                fLostReason = gst.GetField("lostreason", AnyMember);
                fMovements = gst.GetField("movements", AnyMember);
                fEntities = gst.GetField("entities", AnyMember);
                fPlayer = gst.GetField("player", AnyMember);
                fFork = gst.GetField("fork", AnyMember);
                fMetaGame = gst.GetField("metagame", AnyMember);
                fSausageLost = gst.GetField("sausagelost", AnyMember);
                fPushesToTry = gst.GetField("pushestotry", AnyMember);
                fPushTargetLevel = gst.GetField("pushtargetlevel", AnyMember);
                fLevelCompleted = gst.GetField("levelcompleted", AnyMember);
                fIslandIndex = gst.GetField("islandindex", AnyMember);

                Type et = fPlayer != null ? fPlayer.FieldType : null;
                if (et != null)
                {
                    fPos = et.GetField("pos", AnyMember);
                    fType = et.GetField("type", AnyMember);
                    fId = et.GetField("id", AnyMember);
                    fDir = et.GetField("direction", AnyMember);
                    fStuckTo = et.GetField("stuckto", AnyMember);
                    fRot = et.GetField("rot", AnyMember);
                    fCookData = et.GetField("cookdata", AnyMember);
                    fPivot = et.GetField("pivot", AnyMember);
                    fDat = et.GetField("dat", AnyMember);
                    fMask = et.GetField("mask", AnyMember);
                    mDecoration = et.GetMethod("Decoration", AnyMember, null, Type.EmptyTypes, null);

                    if (fPos != null)
                    {
                        Type ct = fPos.FieldType;
                        fCoordX = ct.GetField("x", AnyMember);
                        fCoordY = ct.GetField("y", AnyMember);
                        fCoordZ = ct.GetField("z", AnyMember);
                    }
                    if (fMask != null)
                    {
                        Type imt = fMask.FieldType;
                        fMaskGrid = imt.GetField("mask", AnyMember);
                        fMaskOffset = imt.GetField("offset", AnyMember);
                    }
                }
                if (fMetaGame != null)
                {
                    Type mgt = fMetaGame.FieldType;
                    fIslandMasks = mgt.GetField("islandmasks", AnyMember);
                    fMetaIslands = mgt.GetField("islands", AnyMember);
                    fMetaPlayerPositions = mgt.GetField("playerpositions", AnyMember);
                    if (fIslandMasks != null)
                        mDictGetItem = fIslandMasks.FieldType.GetMethod("get_Item", AnyMember, null, new Type[] { typeof(string) }, null);
                }
                initialized = true;
            }
        }

        static void ReadCoord(object coord, out int x, out int y, out int z)
        {
            x = (int)fCoordX.GetValue(coord);
            y = (int)fCoordY.GetValue(coord);
            z = (int)fCoordZ.GetValue(coord);
        }

        public static GameStatus ReadStatus(object game)
        {
            GameStatus st = new GameStatus();
            st.LostReason = "";
            if (game == null) return st;
            try
            {
                Type gt = game.GetType();
                FieldInfo fg = fGameState ?? gt.GetField("gamestate", AnyMember);
                object gs = fg != null ? fg.GetValue(game) : null;
                Init(game, gs);
                if (gs == null || (fLeaving != null && (bool)fLeaving.GetValue(game)))
                    return st;

                st.Valid = true;
                st.Overworld = fOverworld != null && (bool)fOverworld.GetValue(gs);
                UnityEngine.GameObject esc = fEscMenu != null ? fEscMenu.GetValue(game) as UnityEngine.GameObject : null;
                st.Paused = esc != null && esc.activeSelf;
                st.EndingSequence = fEndingSeq != null && (bool)fEndingSeq.GetValue(null);
                st.Exiting = fExitSeq != null && (bool)fExitSeq.GetValue(game);
                st.Transitioning = fPushesToTry != null && (int)fPushesToTry.GetValue(gs) > 0;
                st.Won = fWon != null && (bool)fWon.GetValue(gs);
                IList moves = fMovements != null ? fMovements.GetValue(gs) as IList : null;
                st.Moving = moves != null && moves.Count > 0;
                IList undos = fUndoStates != null ? fUndoStates.GetValue(game) as IList : null;
                st.UndoCount = undos != null ? undos.Count : 0;
                st.NoMoreUndo = fNoMoreUndo != null && (bool)fNoMoreUndo.GetValue(game);

                string reason = fLostReason != null ? ((fLostReason.GetValue(gs) as string) ?? "").Trim() : "";
                bool lost = (fLost != null && (bool)fLost.GetValue(game)) || reason.Length > 0;
                if (!lost)
                {
                    object player = fPlayer != null ? fPlayer.GetValue(gs) : null;
                    if (player != null)
                    {
                        int px, py, pz;
                        ReadCoord(fPos.GetValue(player), out px, out py, out pz);
                        if (pz < -2) { lost = true; reason = "Drowned"; }
                    }
                }
                if (!lost)
                {
                    object fork = fFork != null ? fFork.GetValue(gs) : null;
                    if (fork != null)
                    {
                        int fx, fy, fz;
                        ReadCoord(fPos.GetValue(fork), out fx, out fy, out fz);
                        if (fz < -2) { lost = true; reason = "Fork Lost"; }
                    }
                }
                if (!lost && fSausageLost != null && (bool)fSausageLost.GetValue(gs))
                {
                    lost = true;
                    reason = "Sausage Lost";
                }
                if (!lost && !st.Overworld)
                {
                    IList ents = fEntities != null ? fEntities.GetValue(gs) as IList : null;
                    if (ents != null)
                    {
                        for (int i = 0; i < ents.Count; i++)
                        {
                            object e = ents[i];
                            if (e == null) continue;
                            if (Convert.ToInt32(fType.GetValue(e)) != 3) continue;
                            string edat = fDat != null ? (fDat.GetValue(e) as string) : null;
                            if (!string.IsNullOrEmpty(edat))
                            {
                                char c0 = edat[0];
                                if (c0 == 'B') { lost = true; reason = "Burned"; break; }
                                if (c0 == 'L') { lost = true; reason = "Lost"; break; }
                            }
                        }
                    }
                }
                st.Lost = lost;
                st.LostReason = reason;
            }
            catch { st.Valid = false; }
            return st;
        }

        public static string ExecuteUndo(object game, int count)
        {
            if (count < 1 || count > 128) return "invalid";
            GameStatus st = ReadStatus(game);
            if (!st.Valid) return "not_ready";
            if (st.Paused) return "paused";
            if (st.EndingSequence || st.Exiting || st.Transitioning) return "transition";
            if (mDoUndo == null) return "error: DoUndo not found";

            bool startOverworld = st.Overworld;
            int undone = 0;
            string suffix = "";
            for (int i = 0; i < count; i++)
            {
                st = ReadStatus(game);
                if (!st.Valid || st.UndoCount <= 0 || st.NoMoreUndo)
                {
                    suffix = " limit";
                    break;
                }
                int before = st.UndoCount;
                mDoUndo.Invoke(game, null);
                st = ReadStatus(game);
                if (!st.Valid)
                {
                    suffix = " unknown";
                    break;
                }
                if (st.UndoCount < before) undone++;
                if (startOverworld != st.Overworld || st.Transitioning || st.Exiting || st.EndingSequence)
                {
                    suffix = " transition";
                    break;
                }
                if (st.UndoCount >= before)
                {
                    suffix = " limit";
                    break;
                }
            }
            return "undone " + undone + suffix;
        }

        public static string ExecuteRestart(object game)
        {
            GameStatus st = ReadStatus(game);
            if (!st.Valid) return "not_ready";
            if (st.Paused) return "paused";
            if (st.EndingSequence || st.Exiting || st.Transitioning) return "transition";
            if (st.Overworld) return "refused overworld";
            if (mDoRestart == null) return "error: DoRestart not found";
            mDoRestart.Invoke(game, null);
            return "restarted";
        }

        public static string Capture(object game, bool isTitle, int viewRadius, MapSession session, string request)
        {
            try
            {
                BoardSnapshot snap = new BoardSnapshot();
                if (isTitle)
                {
                    snap.Scene = "title";
                    snap.State = "idle";
                    return session.Render(snap, request);
                }
                if (game == null)
                {
                    snap.Scene = "loading";
                    snap.State = "idle";
                    return session.Render(snap, request);
                }

                Type gt = game.GetType();
                object gs = (fGameState ?? gt.GetField("gamestate", AnyMember)).GetValue(game);
                Init(game, gs);

                if (gs == null || (fLeaving != null && (bool)fLeaving.GetValue(game)))
                {
                    snap.Scene = "loading";
                    snap.State = "idle";
                    return session.Render(snap, request);
                }

                GameStatus st = ReadStatus(game);
                if (st.Paused)
                {
                    snap.Scene = "menu";
                    snap.State = "paused";
                    return session.Render(snap, request);
                }

                bool overworld = st.Overworld;
                string name = "";
                if (!overworld && fLevelNameText != null && pTextMeshText != null)
                {
                    object tm = fLevelNameText.GetValue(game);
                    if (tm != null) name = (pTextMeshText.GetValue(tm, null) as string) ?? "";
                }
                if (name.Length == 0 && fDisplayName != null) name = (fDisplayName.GetValue(gs) as string) ?? "";
                if (name.Length == 0 && fCurLevel != null) name = (fCurLevel.GetValue(game) as string) ?? "";
                if (name.Length == 0 && fLoadedLevel != null) name = (fLoadedLevel.GetValue(null) as string) ?? "";
                snap.LevelName = name.Replace('\r', ' ').Replace('\n', ' ').Trim();

                snap.Scene = overworld ? "overworld" : "level";
                if (overworld)
                    snap.ViewRadius = ObserveFormatter.ClampRadius(viewRadius > 0 ? viewRadius : ObserveFormatter.DefaultOverworldRadius);

                if (st.Exiting || st.Transitioning) snap.State = "exiting";
                else if (st.Lost) { snap.State = "lost"; snap.LostReason = st.LostReason; }
                else if (st.Won) snap.State = "won";
                else if (st.Moving) snap.State = "animating";
                else snap.State = "idle";

                object player = fPlayer != null ? fPlayer.GetValue(gs) : null;
                object fork = fFork != null ? fFork.GetValue(gs) : null;
                int spearedId = -1;

                if (player != null)
                {
                    snap.HasPlayer = true;
                    ReadCoord(fPos.GetValue(player), out snap.PlayerX, out snap.PlayerY, out snap.PlayerZ);
                    snap.PlayerDir = Convert.ToInt32(fDir.GetValue(player));
                    int stuck = (int)fStuckTo.GetValue(player);
                    if (stuck >= 0) spearedId = stuck;
                }

                if (snap.State == "exiting")
                    return session.Render(snap, request);

                if (fShowingBriefing != null && (bool)fShowingBriefing.GetValue(game) && fBriefingText != null && pTextMeshText != null)
                {
                    object bt = fBriefingText.GetValue(game);
                    if (bt != null)
                    {
                        string rawBrief = (pTextMeshText.GetValue(bt, null) as string) ?? "";
                        snap.BriefingText = CollapseWhitespace(rawBrief);
                    }
                }

                if (fork != null)
                {
                    snap.HasFork = true;
                    snap.ForkDetached = true;
                    ReadCoord(fPos.GetValue(fork), out snap.ForkX, out snap.ForkY, out snap.ForkZ);
                    snap.ForkDir = Convert.ToInt32(fDir.GetValue(fork));
                    int fstuck = (int)fStuckTo.GetValue(fork);
                    if (fstuck >= 0) spearedId = fstuck;
                }
                else if (snap.HasPlayer)
                {
                    int dx, dy;
                    ObserveFormatter.DirOffset(snap.PlayerDir, out dx, out dy);
                    snap.HasFork = true;
                    snap.ForkDetached = false;
                    snap.ForkX = snap.PlayerX + dx;
                    snap.ForkY = snap.PlayerY + dy;
                    snap.ForkZ = snap.PlayerZ;
                    snap.ForkDir = snap.PlayerDir;
                }

                object mg = fMetaGame != null ? fMetaGame.GetValue(gs) : null;
                object islandMasks = (mg != null && fIslandMasks != null) ? fIslandMasks.GetValue(mg) : null;

                bool crop = overworld && snap.HasPlayer && snap.PlayerX > -100000 && snap.PlayerX < 100000 && snap.PlayerY > -100000 && snap.PlayerY < 100000;
                int winMinX = crop ? (snap.PlayerX - snap.ViewRadius) : int.MinValue;
                int winMaxX = crop ? (snap.PlayerX + snap.ViewRadius) : int.MaxValue;
                int winMinY = crop ? (snap.PlayerY - snap.ViewRadius) : int.MinValue;
                int winMaxY = crop ? (snap.PlayerY + snap.ViewRadius) : int.MaxValue;

                if (overworld)
                    CollectOverworldLevels(snap, gs, mg);

                string pushTarget = fPushTargetLevel != null ? ((fPushTargetLevel.GetValue(gs) as string) ?? "") : "";
                IList entities = fEntities != null ? fEntities.GetValue(gs) as IList : null;
                if (entities != null)
                {
                    for (int i = 0; i < entities.Count; i++)
                    {
                        object e = entities[i];
                        if (e == null) continue;
                        int type = Convert.ToInt32(fType.GetValue(e));
                        int ex, ey, ez;
                        ReadCoord(fPos.GetValue(e), out ex, out ey, out ez);

                        if (type == 0) // ground
                        {
                            if (ez < -2) continue;
                            if (crop && (ex < winMinX || ex > winMaxX || ey < winMinY || ey > winMaxY)) continue;
                            if (mDecoration != null && (bool)mDecoration.Invoke(e, null)) continue;
                            snap.Tiles.Add(new TileCell(ex, ey, ez, '#'));
                        }
                        else if (type == 1) // bbq
                        {
                            if (ez < -2) continue;
                            if (crop && (ex < winMinX || ex > winMaxX || ey < winMinY || ey > winMaxY)) continue;
                            snap.Tiles.Add(new TileCell(ex, ey, ez, 'G'));
                        }
                        else if (type == 4) // ladder
                        {
                            if (ez < -2) continue;
                            if (crop && (ex < winMinX || ex > winMaxX || ey < winMinY || ey > winMaxY)) continue;
                            int ldir = Convert.ToInt32(fDir.GetValue(e));
                            snap.Tiles.Add(new TileCell(ex, ey, ez, 'L'));
                            snap.Ladders.Add(new LadderInfo(ex, ey, ez, ldir));
                        }
                        else if (type == 6) // barrier
                        {
                            if (ez < -2) continue;
                            if (crop && (ex < winMinX || ex > winMaxX || ey < winMinY || ey > winMaxY)) continue;
                            snap.Tiles.Add(new TileCell(ex, ey, ez, 'X'));
                        }
                        else if (type == 3 || type == 5) // sausage / spectralsausage
                        {
                            string edat = fDat != null ? (fDat.GetValue(e) as string) : null;
                            bool isLostSausage = !string.IsNullOrEmpty(edat) && edat[0] == 'L';
                            // Sunken overworld sausages sit underwater (z <= -5) without 'L' flag.
                            if (!isLostSausage && ez <= -5 && ez > -100000) continue;
                            int sdir = Convert.ToInt32(fDir.GetValue(e));
                            if (crop)
                            {
                                int sdx, sdy;
                                ObserveFormatter.DirOffset(sdir, out sdx, out sdy);
                                bool in0 = ex >= winMinX && ex <= winMaxX && ey >= winMinY && ey <= winMaxY;
                                bool in1 = (ex + sdx) >= winMinX && (ex + sdx) <= winMaxX && (ey + sdy) >= winMinY && (ey + sdy) <= winMaxY;
                                if (!in0 && !in1) continue;
                            }
                            int eid = (int)fId.GetValue(e);
                            snap.Sausages.Add(ReadSausage(e, ex, ey, ez, sdir, eid, eid == spearedId, type == 5));
                        }
                        else if (type == 8) // island (overworld: all static; level: main island static, others movable blocks)
                        {
                            if (ez < -5) continue;
                            string edat = fDat != null ? ((fDat.GetValue(e) as string) ?? "") : "";
                            bool isStatic = overworld || (pushTarget.Length > 0 && edat == pushTarget);
                            bool includeUnfinishedBlockers = overworld && fCookData != null && (int)fCookData.GetValue(e) == 0;
                            ExpandIsland(snap, e, ex, ey, ez, islandMasks, isStatic, includeUnfinishedBlockers, crop, winMinX, winMaxX, winMinY, winMaxY);
                        }
                    }
                }

                return session.Render(snap, request);
            }
            catch (Exception e)
            {
                return "error: " + e.GetType().Name + ": " + e.Message;
            }
        }

        static string CollapseWhitespace(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            bool prevSpace = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r' || ch == '\n' || ch == '\t' || ch == ' ')
                {
                    if (!prevSpace && sb.Length > 0) { sb.Append(' '); prevSpace = true; }
                }
                else
                {
                    sb.Append(ch);
                    prevSpace = false;
                }
            }
            int len = sb.Length;
            while (len > 0 && sb[len - 1] == ' ') len--;
            return sb.ToString(0, len);
        }

        static void CollectOverworldLevels(BoardSnapshot snap, object gs, object mg)
        {
            if (mg == null || fMetaPlayerPositions == null || fIslandIndex == null) return;
            IDictionary playerPositions = fMetaPlayerPositions.GetValue(mg) as IDictionary;
            IDictionary islandIndex = fIslandIndex.GetValue(gs) as IDictionary;
            if (playerPositions == null || islandIndex == null) return;

            IDictionary metaIslands = fMetaIslands != null ? (fMetaIslands.GetValue(mg) as IDictionary) : null;
            IList completedList = fLevelCompleted != null ? (fLevelCompleted.GetValue(gs) as IList) : null;
            Dictionary<string, bool> completedSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (completedList != null)
            {
                for (int i = 0; i < completedList.Count; i++)
                {
                    string key = completedList[i] as string;
                    if (!string.IsNullOrEmpty(key)) completedSet[key] = true;
                }
            }

            PropertyInfo pKvKey = null;
            PropertyInfo pKvVal = null;

            foreach (DictionaryEntry de in playerPositions)
            {
                string key = de.Key as string;
                if (string.IsNullOrEmpty(key)) continue;
                if (!islandIndex.Contains(key)) continue;
                object island = islandIndex[key];
                if (island == null) continue;

                int ix, iy, iz;
                ReadCoord(fPos.GetValue(island), out ix, out iy, out iz);
                // Sunken / locked islands sit underwater (z < -5); never expose them.
                if (iz < -5 || ix <= -100000 || ix >= 100000 || iy <= -100000 || iy >= 100000) continue;

                object kv = de.Value;
                if (kv == null) continue;
                if (pKvKey == null)
                {
                    Type kvt = kv.GetType();
                    pKvKey = kvt.GetProperty("Key", AnyMember);
                    pKvVal = kvt.GetProperty("Value", AnyMember);
                }
                if (pKvKey == null || pKvVal == null) continue;

                object offCoord = pKvKey.GetValue(kv, null);
                int ox, oy, oz;
                ReadCoord(offCoord, out ox, out oy, out oz);
                int dir = Convert.ToInt32(pKvVal.GetValue(kv, null));

                string dispName = key;
                if (metaIslands != null && metaIslands.Contains(key) && fDisplayName != null)
                {
                    object subGs = metaIslands[key];
                    if (subGs != null)
                    {
                        string dn = (fDisplayName.GetValue(subGs) as string) ?? "";
                        dn = CollapseWhitespace(dn);
                        if (dn.Length > 0) dispName = dn;
                    }
                }

                bool done = completedSet.ContainsKey(key);
                snap.OverworldLevels.Add(new OverworldLevelInfo(key, dispName, ix + ox, iy + oy, iz + oz, dir, done));
            }
        }

        static void ExpandIsland(
            BoardSnapshot snap,
            object island,
            int ex,
            int ey,
            int ez,
            object islandMasks,
            bool asStaticTerrain,
            bool includeUnfinishedBlockers,
            bool crop,
            int winMinX,
            int winMaxX,
            int winMinY,
            int winMaxY)
        {
            object mask = fMask != null ? fMask.GetValue(island) : null;
            if (mask == null && islandMasks != null && mDictGetItem != null && fDat != null)
            {
                string dat = fDat.GetValue(island) as string;
                if (!string.IsNullOrEmpty(dat))
                {
                    try { mask = mDictGetItem.Invoke(islandMasks, new object[] { dat }); }
                    catch { mask = null; }
                }
            }
            if (mask == null || fMaskGrid == null || fMaskOffset == null) return;
            int[][][] grid = fMaskGrid.GetValue(mask) as int[][][];
            if (grid == null || grid.Length == 0) return;
            int ox, oy, oz;
            ReadCoord(fMaskOffset.GetValue(mask), out ox, out oy, out oz);

            if (crop)
            {
                int baseX = ex + ox;
                int baseY = ey + oy;
                int lenX = grid.Length;
                if (baseX + lenX - 1 < winMinX || baseX > winMaxX)
                    return;
                int lenY = (grid[0] != null) ? grid[0].Length : 0;
                if (lenY > 0 && (baseY + lenY - 1 < winMinY || baseY > winMaxY))
                    return;
            }

            BlockInfo blk = asStaticTerrain ? null : new BlockInfo();
            for (int lx = 0; lx < grid.Length; lx++)
            {
                int wx = ex + ox + lx;
                if (crop && (wx < winMinX || wx > winMaxX)) continue;
                int[][] yz = grid[lx];
                if (yz == null) continue;
                for (int ly = 0; ly < yz.Length; ly++)
                {
                    int wy = ey + oy + ly;
                    if (crop && (wy < winMinY || wy > winMaxY)) continue;
                    int[] zArr = yz[ly];
                    if (zArr == null) continue;
                    for (int lz = 0; lz < zArr.Length; lz++)
                    {
                        int v = zArr[lz];
                        if (v == 0) continue;
                        if (v < 0)
                        {
                            if (asStaticTerrain && includeUnfinishedBlockers && v == -1)
                            {
                                int wzb = ez + oz + lz;
                                if (wzb >= -2)
                                    snap.Tiles.Add(new TileCell(wx, wy, wzb, 'X'));
                            }
                            continue;
                        }
                        int wz = ez + oz + lz;
                        if (asStaticTerrain)
                        {
                            if (wz < -2) continue;
                            if (v == 2 || v == 20)
                                snap.Tiles.Add(new TileCell(wx, wy, wz, 'G'));
                            else if (v >= 3 && v <= 6)
                            {
                                snap.Tiles.Add(new TileCell(wx, wy, wz, 'L'));
                                snap.Ladders.Add(new LadderInfo(wx, wy, wz, v - 3));
                            }
                            else
                                snap.Tiles.Add(new TileCell(wx, wy, wz, '#'));
                        }
                        else
                        {
                            if (v == 2 || v == 20)
                                blk.Cells.Add(new BlockCell(wx, wy, wz, 'G', 8));
                            else if (v >= 3 && v <= 6)
                                blk.Cells.Add(new BlockCell(wx, wy, wz, 'L', v - 3));
                            else if (v >= 9 && v <= 12)
                                blk.Cells.Add(new BlockCell(wx, wy, wz, '+', 8));
                            else
                                blk.Cells.Add(new BlockCell(wx, wy, wz, '#', 8));
                        }
                    }
                }
            }
            if (blk != null && blk.Cells.Count > 0)
                snap.Blocks.Add(blk);
        }
    }
}
