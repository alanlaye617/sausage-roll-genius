using System;
using RollInput;

class InputTests
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception(test);
        Console.WriteLine("PASS " + test);
    }

    static void Main()
    {
        Sequence s = new Sequence("UURDL");
        foreach (int expected in new int[] {0,8,0,8,3,8,1,8,2,8})
            if (s.Poll(8,8) != expected) throw new Exception("Unexpected direction");
        Check(s.Result == "done" && s.Sent == 5 && s.Poll(8,8) == 8, "repeat and release");

        s = new Sequence("LL");
        s.Poll(8,8);
        Check(s.Poll(8,2) == 8 && s.Result == "blocked" && s.Sent == 1
            && s.Poll(8,8) == 8, "stop after rejected move");

        s = new Sequence("RL");
        s.Poll(8,8);
        Check(s.Poll(1,8) == 1 && s.Result == "manual" && s.Sent == 1, "manual override");

        s = new Sequence("UL?D");
        Check(s.Poll(8,8) == 8 && s.Result == "invalid" && s.Sent == 0, "reject whole invalid batch");

        TestObserveFlatLevelAndVisibleTopFaces();
        TestObserveMultiHeightLadderAndFork();
        TestObserveNonLevelScenes();
        TestAutoStopAndReceipts();
        TestScreenshotProtocol();
    }

    static void TestScreenshotProtocol()
    {
        Check(ScreenshotProtocol.NormalizeFormat("") == "png" && ScreenshotProtocol.NormalizeFormat(" PNG ") == "png", "screenshot default and png format");
        Check(ScreenshotProtocol.NormalizeFormat("jpeg") == "jpg" && ScreenshotProtocol.NormalizeFormat("JPG") == "jpg", "screenshot jpg/jpeg normalization");
        Check(ScreenshotProtocol.NormalizeFormat("bmp") == null, "screenshot reject unsupported format");
        Check(ScreenshotProtocol.FormatOk("png", 1280, 720) == "ok png 1280x720"
            && ScreenshotProtocol.FormatError("line1\nline2") == "error line1 line2", "screenshot ok and single-line error receipts");
    }

    static void TestAutoStopAndReceipts()
    {
        string detail;
        Check(Sequence.CheckStopReason(false, false, false, false, false, false, "", out detail) == null, "continue on normal state");
        Check(Sequence.CheckStopReason(false, true, false, false, false, false, "", out detail) == "transition", "stop on level/overworld switch");
        Check(Sequence.CheckStopReason(false, false, true, false, false, false, "", out detail) == "transition", "stop on transition push");
        Check(Sequence.CheckStopReason(false, false, false, false, true, false, "", out detail) == "won", "stop on level won");
        Check(Sequence.CheckStopReason(false, false, false, false, false, true, "Burnt", out detail) == "lost" && detail == "Burnt", "stop on lost with reason");
        Check(Sequence.FormatReceipt("blocked", 2, 1, "") == "blocked 2 undo 1", "format blocked receipt with undo count");
        Check(Sequence.FormatReceipt("lost", 3, 2, "Drowned") == "lost 3 undo 2 (Drowned)", "format lost receipt with detail");
    }

    static void TestObserveFlatLevelAndVisibleTopFaces()
    {
        // Flat starter level (Land's End): y increases downward (D=y+1), ground at z=-2 => h=-1.
        BoardSnapshot snap = new BoardSnapshot();
        snap.Scene = "level";
        snap.State = "idle";
        snap.LevelName = "Land's End";
        snap.HasPlayer = true;
        snap.PlayerX = 1; snap.PlayerY = -2; snap.PlayerZ = -1; snap.PlayerDir = 3; // R
        snap.HasFork = true;
        snap.ForkDetached = false;
        snap.ForkX = 2; snap.ForkY = -2; snap.ForkZ = -1; snap.ForkDir = 3;

        snap.Tiles.Add(new TileCell(1, -2, -2, '#'));
        snap.Tiles.Add(new TileCell(2, -2, -2, '#'));
        for (int x = 0; x <= 3; x++)
        {
            snap.Tiles.Add(new TileCell(x, -1, -2, '#'));
            snap.Tiles.Add(new TileCell(x, 2, -2, '#'));
        }
        for (int y = 0; y <= 1; y++)
        {
            snap.Tiles.Add(new TileCell(0, y, -2, '#'));
            snap.Tiles.Add(new TileCell(1, y, -2, 'G'));
            snap.Tiles.Add(new TileCell(2, y, -2, 'G'));
            snap.Tiles.Add(new TileCell(3, y, -2, '#'));
        }

        // Left sausage: pos=(0,1) dir=U(0) => end=(0,0). Normalized top-to-bottom => (0,0)-(0,1).
        // Bottom faces cooked (d3=1 at pos, d0=2 at end), top faces raw (d2=0, d1=0), rot=0.
        // Both sides follow the same normalized endpoint order.
        int cookBottomOnly = 2 + (0 * 4) + (0 * 16) + (1 * 64);
        snap.Sausages.Add(new SausageInfo(0, 1, -1, 0, 0, cookBottomOnly, 0, false, false));

        // Right sausage: pos=(3,0) dir=D(1) => end=(3,1).
        // rot=1 => visible top is d3 at pos (burnt=3) and d0 at end (cooked=1); bottom d2=0, d1=0.
        int cookFlipped = 1 + (0 * 4) + (0 * 16) + (3 * 64);
        snap.Sausages.Add(new SausageInfo(3, 0, -1, 1, 1, cookFlipped, 0, false, false));

        string text = ObserveFormatter.Format(snap);
        Check(text.Contains("h_base: -1") && text.Contains("axes: R=x+1 D=y+1") && !text.Contains("grid (height)"), "flat level omits height grid");
        Check(text.Contains("-2:  .  #  #  .") && text.Contains(" 0:  #  G  G  #"), "terrain grid rows y-ascending");
        Check(text.Contains("player:  (1,-2) h=-1 facing=R") && text.Contains("fork:    (2,-2) h=-1 (over #)"), "player and fork");
        Check(text.Contains("sausage: (0,0)-(0,1) h=-1 orient=V top=[raw, raw] bottom=[cooked, cooked]"), "rot=0 faces");
        Check(text.Contains("sausage: (3,0)-(3,1) h=-1 orient=V top=[burnt, cooked] bottom=[raw, raw]"), "rot=1 faces");

        MapSession map = new MapSession();
        string first = map.Render(snap, "id");
        Check(first.Contains("#P") && first.Contains("#F") && first.Contains("#S1")
            && first.Contains("S1 (0,0,-1)D rr/cc") && first.Contains("S2 (3,0,-1)D bc/rr"),
            "compact overlay preserves terrain and both sides");
        string token = first.Substring(first.IndexOf("rev=")+4,12);
        snap.PlayerDir = 2;
        string delta = map.Render(snap, "id delta=" + token);
        Check(delta.Contains("delta=" + token) && delta.Contains("P (1,-2,-1)R -> (1,-2,-1)L")
            && !delta.Contains("S1"), "delta reports only changed entities");
        Check(map.Render(snap, "id delta=" + token).Contains("#S1"), "missed revision forces a fresh map");

        SausageInfo original = new SausageInfo(0,1,-1,0,0,cookBottomOnly,0,false,false);
        original.EntityId = 44;
        SausageInfo rolled = new SausageInfo(1,1,-1,0,1,cookBottomOnly,0,false,false);
        rolled.EntityId = 44;
        SausageInfo grilled = new SausageInfo(1,1,-1,0,1,cookBottomOnly + 16,0,false,false);
        grilled.EntityId = 44;
        snap.Sausages[0] = original;
        map.Reset();
        string start = map.Render(snap,"id");
        map.BeginBatch(snap.Sausages);
        snap.Sausages[0] = rolled;
        map.AfterStep(1,snap.Sausages);
        snap.Sausages[0] = grilled;
        map.AfterStep(2,snap.Sausages);
        string result = map.Render(snap,"id delta=" + start.Substring(start.IndexOf("rev=")+4,12));
        Check(result.Contains("delta=") && result.Contains("S1 (0,0,-1)D rr/cc -> (1,0,-1)D cc/rc")
            && result.EndsWith("events:\n  2 S1 (1,1,-1) bottom raw>cooked")
            && !map.Render(snap,"id").Contains("events:"), "rolling is not cooking, events delivered once");
    }

    static void TestObserveMultiHeightLadderAndFork()
    {
        BoardSnapshot snap = new BoardSnapshot();
        snap.Scene = "level";
        snap.State = "idle";
        snap.HasPlayer = true;
        snap.PlayerX = 0; snap.PlayerY = 0; snap.PlayerZ = 1; snap.PlayerDir = 0;
        snap.HasFork = true;
        snap.ForkDetached = true;
        snap.ForkX = 2; snap.ForkY = 0; snap.ForkZ = 2; snap.ForkDir = 2;

        snap.Tiles.Add(new TileCell(0, 0, 0, '#'));
        snap.Tiles.Add(new TileCell(1, 0, 0, '#'));
        snap.Tiles.Add(new TileCell(1, 0, 1, 'L'));
        snap.Tiles.Add(new TileCell(2, 0, 1, '#'));
        snap.Tiles.Add(new TileCell(2, 1, 1, '#'));
        snap.Tiles.Add(new TileCell(2, 1, 2, 'X')); // barrier sitting on h=2 ground

        snap.Ladders.Add(new LadderInfo(1, 0, 1, 2)); // facing L, z=1 => h=1..2
        snap.Ladders.Add(new LadderInfo(1, 0, 2, 2)); // stacked => merges to h=1..3

        // Horizontal sausage given right-to-left: pos=(2,0) dir=L(2) => end=(1,0).
        // rot=0: pos top=d2=1(cooked), end top=d1=0(raw). Normalized left-to-right => (1,0)-(2,0) top=[raw, cooked].
        int cook = 0 + (0 * 4) + (1 * 16) + (0 * 64);
        snap.Sausages.Add(new SausageInfo(2, 0, 2, 2, 0, cook, 1, true, false));

        // Two stacked movable blocks over water (yellow L-block + purple cube)
        BlockInfo blk1 = new BlockInfo();
        blk1.Cells.Add(new BlockCell(0, 1, -2, '#', 8));
        blk1.Cells.Add(new BlockCell(0, 1, -1, 'L', 1));
        blk1.Cells.Add(new BlockCell(0, 1, 0, 'L', 1));
        blk1.Cells.Add(new BlockCell(1, 1, 1, '#', 8));
        snap.Blocks.Add(blk1);

        BlockInfo blk2 = new BlockInfo();
        blk2.Cells.Add(new BlockCell(1, 1, 2, '+', 8));
        snap.Blocks.Add(blk2);

        string text = ObserveFormatter.Format(snap);
        Check(text.Contains("h_range: 1..3") && text.Contains("grid (height):"), "multi-height emits height grid");
        Check(text.Contains("1:  B1 B2*   X") && text.Contains("0:   #   L   #"), "stacked blocks B1/B2* and barrier/ladder on terrain grid");
        Check(text.Contains("fork:    (2,0) h=2 detached facing=L (over #)"), "detached fork details");
        Check(text.Contains("sausage: (1,0)-(2,0) h=2 orient=H top=[raw, cooked] [speared] [pivot]"), "normalize horizontal sausage endpoints and top order");
        Check(text.Contains("ladder:  (1,0) h=1..3 facing=L"), "merge stacked ladders");
        Check(text.Contains("block#1 (over .): (0,1) h=-2..-1/-1..1[ladder=D], (1,1) h=1..2") && text.Contains("block#2 (over .): (1,1) h=2..3[+]"), "stacked blocks show exact 3D height spans and under info");

        // Multi-row raft block (like The Stone Tree) renders compact local mini-grid
        BoardSnapshot raft = new BoardSnapshot();
        raft.Scene = "level";
        raft.State = "idle";
        raft.LevelName = "The Stone Tree";
        BlockInfo tree = new BlockInfo();
        for (int rx = 0; rx <= 2; rx++)
            for (int ry = 0; ry <= 2; ry++)
                tree.Cells.Add(new BlockCell(rx, ry, -2, '#', 8));
        tree.Cells.Add(new BlockCell(1, 1, -1, '#', 8));
        tree.Cells.Add(new BlockCell(1, 1, 0, '#', 8));
        tree.Cells.Add(new BlockCell(1, 0, 0, '#', 8));
        tree.Cells.Add(new BlockCell(0, 1, 0, '#', 8));
        tree.Cells.Add(new BlockCell(2, 1, 0, '#', 8));
        tree.Cells.Add(new BlockCell(1, 2, 0, '#', 8));
        raft.Blocks.Add(tree);
        string raftText = ObserveFormatter.Format(raft);
        Check(raftText.Contains("level: The Stone Tree") && raftText.Contains("B1 B1 B1") && raftText.Contains("block#1 (x=0..2, y=0..2, over .):") && raftText.Contains("-2..-1/0..1"), "multi-row block renders aligned mini-grid");

        // Hollow static terrain: 2-story tunnel over grill + floating bridge over water
        BoardSnapshot tunnel = new BoardSnapshot();
        tunnel.Scene = "level";
        tunnel.State = "idle";
        tunnel.Tiles.Add(new TileCell(0, 0, -2, '#'));
        tunnel.Tiles.Add(new TileCell(1, 0, -2, 'G')); // lower grill floor at h=-1
        tunnel.Tiles.Add(new TileCell(1, 0, 0, '#'));  // upper bridge at h=1 (air gap at z=-1)
        tunnel.Tiles.Add(new TileCell(2, 0, 0, '#'));  // floating arch over water (minZ=0)
        string tunnelText = ObserveFormatter.Format(tunnel);
        tunnel.Tiles.Add(new TileCell(1,0,11,'#'));
        MapSession session = new MapSession();
        string compact = session.Render(tunnel,"id");
        string section = session.Render(tunnel,"id y=0");
        Check(compact.Contains("#12*") && compact.Contains("overhangs:") && !compact.Contains("grid (height)")
            && section.Contains("h=12 1:#") && section.Contains("h=-1 0:# 1:G")
            && !section.Contains("h=11 "), "sparse slice preserves bridge and grill across twelve heights");
        Check(tunnelText.Contains("0:  # #* #*") && tunnelText.Contains("overhangs:") && tunnelText.Contains("(1,0) h=-2..-1[bbq]/0..1") && tunnelText.Contains("(2,0) h=0..1 (over .)"), "hollow static terrain marks #* and lists overhangs");

        // Movable blocks covering mixed static terrain (e.g. grill + ground + water) must expose occluded static tiles,
        // and grills on movable blocks themselves must show [bbq].
        BoardSnapshot mixed = new BoardSnapshot();
        mixed.Scene = "level";
        mixed.State = "idle";
        mixed.Tiles.Add(new TileCell(0, 0, -2, '#'));
        mixed.Tiles.Add(new TileCell(1, 0, -2, 'G'));
        mixed.Tiles.Add(new TileCell(0, 2, -2, 'G'));
        mixed.Tiles.Add(new TileCell(1, 2, -2, '#'));
        BlockInfo inlineBlk = new BlockInfo();
        inlineBlk.Cells.Add(new BlockCell(0, 0, 0, '#', 8));
        inlineBlk.Cells.Add(new BlockCell(1, 0, 0, 'G', 8));
        mixed.Blocks.Add(inlineBlk);
        BlockInfo gridBlk = new BlockInfo();
        gridBlk.Cells.Add(new BlockCell(0, 2, 0, '#', 8));
        gridBlk.Cells.Add(new BlockCell(1, 2, 0, '#', 8));
        gridBlk.Cells.Add(new BlockCell(0, 3, 0, '#', 8)); // over water
        mixed.Blocks.Add(gridBlk);
        string mixedText = ObserveFormatter.Format(mixed);
        Check(mixedText.Contains("block#1 (over mixed): (0,0) h=0..1 (over # h=-1), (1,0) h=0..1[bbq] (over G h=-1)"), "inline mixed block reveals occluded static grill and own [bbq]");
        Check(mixedText.Contains("under: (0,2)=G h=-1, (1,2)=# h=-1 (rest .)"), "multi-row mixed block reveals occluded static tiles under mini-grid");
    }

    static void TestObserveNonLevelScenes()
    {
        BoardSnapshot ow = new BoardSnapshot();
        ow.Scene = "overworld";
        ow.State = "idle";
        ow.LevelName = "WorldExplore";
        ow.ViewRadius = 4;
        ow.HasPlayer = true;
        ow.PlayerX = 10; ow.PlayerY = 10; ow.PlayerZ = 1; ow.PlayerDir = 3;
        ow.BriefingText = "Follow the east road.";

        // Tiles inside window (6..14, 6..14) and outside window
        for (int x = 8; x <= 12; x++)
            ow.Tiles.Add(new TileCell(x, 10, 0, '#'));
        ow.Tiles.Add(new TileCell(12, 10, 1, 'X')); // unfinished blocker / barrier
        ow.Tiles.Add(new TileCell(30, 30, 0, '#')); // far outside window -> cropped

        ow.Ladders.Add(new LadderInfo(9, 10, 0, 2));   // inside
        ow.Ladders.Add(new LadderInfo(25, 10, 0, 2));  // outside -> cropped

        int rawCook = 0;
        ow.Sausages.Add(new SausageInfo(11, 10, 1, 1, 0, rawCook, 0, false, false)); // inside
        ow.Sausages.Add(new SausageInfo(40, 40, 1, 3, 0, rawCook, 0, false, false)); // outside -> cropped

        // In-view levels: 1 open (E1), 1 done (no grid tag)
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_a", "Land's End", 8, 10, 1, 3, false));
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_b", "Done Cove", 10, 10, 1, 0, true));
        // Outside levels: 6 open (only closest 5 listed + overflow summary) + 1 done (omitted from nearby_open)
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_done_far", "Old Bay", 20, 10, 1, 1, true));
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o1", "East Pier", 20, 10, 1, 2, false));    // E, dist=10
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o2", "North Ridge", 10, -2, 2, 0, false));  // N, dist=12
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o3", "South Reef", 11, 25, 1, 1, false));   // S, dist=16
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o4", "West Arch", -10, 10, 1, 3, false));   // W, dist=20
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o5", "SE Spire", 25, 25, 3, 0, false));     // SE, dist=30
        ow.OverworldLevels.Add(new OverworldLevelInfo("lvl_o6", "Far Haven", 50, 50, 1, 1, false));    // dist=80 -> overflow

        string owText = ObserveFormatter.Format(ow);
        Check(owText.Contains("scene: overworld | state: idle | level: WorldExplore | view: x=8..12, y=10..11 (r=4)")
            && !owText.Contains("(30,30)") && !owText.Contains("(25,10)") && !owText.Contains("(40,40)")
            && owText.Contains("player:  (10,10) h=1 facing=R")
            && owText.Contains("ladder:  (9,10) h=0..1 facing=L")
            && owText.Contains("sausage: (11,10)-(11,11) h=1 orient=V top=[raw, raw]"), "overworld crops terrain, ladders, and sausages to player radius");
        Check(owText.Contains("10: E1  #  #  #  X")
            && owText.Contains("E1: Land's End @ (8,10) h=1 facing=R [open]")
            && owText.Contains("done: Done Cove @ (10,10) h=1 facing=U [done]")
            && owText.Contains("nearby_open (outside view):")
            && owText.Contains("East Pier @ (20,10) h=1 facing=L [E, dist=10]")
            && owText.Contains("North Ridge @ (10,-2) h=2 facing=U [N, dist=12]")
            && owText.Contains("... and 1 more open levels outside view")
            && !owText.Contains("Old Bay") && !owText.Contains("Far Haven"), "overworld marks open entries, hides done tags, and sorts nearby_open");
        Check(owText.Contains("briefing: Follow the east road.")
            && ObserveFormatter.ParseObserveRadius("abc123", 12) == 12
            && ObserveFormatter.ParseObserveRadius("abc123 radius=20", 12) == 20
            && ObserveFormatter.ParseObserveRadius("radius=2", 12) == 4
            && ObserveFormatter.ParseObserveRadius("radius=999", 12) == 64, "overworld briefing text and radius parsing/clamping");

        BoardSnapshot lost = new BoardSnapshot();
        lost.Scene = "level";
        lost.State = "lost";
        lost.LostReason = "Drowned";
        lost.Tiles.Add(new TileCell(0, 0, -2, '#'));
        // Invalid coord (int.MinValue) for lost sausage must not cause OOM or huge bbox.
        lost.Sausages.Add(new SausageInfo(int.MinValue, int.MinValue, int.MinValue, 0, 0, 0, 0, false, false));
        string lostText = ObserveFormatter.Format(lost);
        Check(lostText.Contains("state: lost (Drowned)") && lostText.Contains("sausage: [lost]") && lostText.Contains("view: x=0..0, y=0..0"), "lost reason and Coord.Invalid sausage safety");

        BoardSnapshot exiting = new BoardSnapshot();
        exiting.Scene = "level";
        exiting.State = "exiting";
        exiting.LevelName = "Land's End";
        exiting.Tiles.Add(new TileCell(100, 100, 0, '#'));
        string exitText = ObserveFormatter.Format(exiting);
        Check(exitText == "scene: level | state: exiting | level: Land's End", "exiting state omits mid-transition grid");
    }
}
