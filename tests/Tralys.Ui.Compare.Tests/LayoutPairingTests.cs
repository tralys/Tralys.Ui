namespace Tralys.Ui.Compare.Tests;

public sealed class LayoutPairingTests
{
    [Test]
    public async Task A_node_that_gained_an_id_pairs_with_its_former_self_wherever_each_tree_holds_it()
    {
        var a = Layout(
            ("Box[0]", 0, 0, 400, 300),
            ("Box[0]/Text[0]", 0, 0, 16, 16),
            ("Box[0]/Box[1]", 0, 20, 400, 280),
            ("Box[0]/Box[1]/Badge[0]/Box#badge", 10, 30, 40, 40)
        );
        var b = Layout(
            ("Box[0]", 0, 0, 400, 300),
            ("Box[0]/Text#title", 2, 0, 16, 16),
            ("Box[0]/Box[1]", 0, 20, 400, 280),
            ("Box[0]/Box[1]/Box[0]/Badge[0]/Box#badge", 300, 200, 40, 40)
        );

        var paired = new Pairing()
            .Run(a.Root, b.Root)
            .Descendants()
            .Select(static pair => (pair.A.Path, pair.B.Path))
            .ToList();

        await Assert.That(paired).Contains(("Box[0]/Text[0]", "Box[0]/Text#title"));
        await Assert
            .That(paired)
            .Contains(
                ("Box[0]/Box[1]/Badge[0]/Box#badge", "Box[0]/Box[1]/Box[0]/Badge[0]/Box#badge")
            );
    }

    [Test]
    public async Task A_wrapper_box_a_refactor_inserted_leaves_what_it_holds_paired_at_its_own_level()
    {
        (string, int, int, int, int)[] Pane(string host) =>
            [
                (host, 0, 0, 640, 300),
                ($"{host}/Grid[0]", 0, 0, 640, 300),
                ($"{host}/Grid[0]/Grid#header", 0, 0, 640, 50),
                ($"{host}/Grid[0]/Grid#header/Text[0]", 0, 0, 86, 28),
                ($"{host}/Grid[0]/Separator[1]/Box[0]", 0, 70, 640, 1),
                ($"{host}/Grid[0]/Section[2]/Box[0]", 0, 90, 640, 200),
            ];
        var a = Layout([("Box[0]", 0, 0, 640, 300), .. Pane("Box[0]/Box[0]")]);
        var b = Layout([.. Pane("Box[0]")]);

        var grid = new Pairing()
            .Run(a.Root, b.Root)
            .Descendants()
            .Single(static pair => pair.A.Path.EndsWith("/Grid[0]", StringComparison.Ordinal));

        await Assert.That(grid.B.Path).IsEqualTo("Box[0]/Grid[0]");
    }

    [Test]
    public async Task A_moved_parent_reports_once_not_on_each_child_it_carried()
    {
        var a = Layout(
            ("Box[0]", 0, 0, 200, 40),
            ("Box[0]/Box[0]", 0, 0, 60, 40),
            ("Box[0]/Box[0]/Icon[0]/Text[0]", 4, 4, 16, 16),
            ("Box[0]/Box[0]/Canvas[1]", 30, 4, 16, 16)
        );
        var b = Layout(
            ("Box[0]", 0, 0, 200, 40),
            ("Box[0]/Box[0]", 10, 0, 60, 40),
            ("Box[0]/Box[0]/Icon[0]/Text[0]", 14, 4, 16, 16),
            ("Box[0]/Box[0]/Canvas[1]", 40, 4, 16, 16)
        );

        var reported = Findings(a, b).Select(static finding => finding.Element).ToList();

        await Assert.That(reported).IsEquivalentTo(["Box[0]/Box[0]"]);
    }

    [Test]
    public async Task A_moved_box_is_a_layout_difference_only_where_what_it_draws_moved()
    {
        var a = Layout(("Box[0]", 0, 0, 400, 300), ("Box[0]/Box[0]", 40, 40, 60, 40));
        var b = Layout(("Box[0]", 0, 0, 400, 300), ("Box[0]/Box[0]", 44, 40, 60, 40));
        var blank = Frame(null);

        var unseen = Score(a, b, blank, blank);
        var drawn = Score(a, b, Frame((40, 40, 60, 40)), Frame((44, 40, 60, 40)));

        await Assert.That(unseen.Findings.Any(static f => f.Class == DiffClass.Layout)).IsFalse();
        await Assert.That(drawn.Findings.Any(static f => f.Class == DiffClass.Layout)).IsTrue();
    }

    [Test]
    public async Task A_box_moved_past_both_frames_edges_is_a_layout_difference_not_dropped_for_want_of_pixels()
    {
        var a = Layout(("Box[0]", 0, 0, 400, 300), ("Box[0]/Box[0]", 40, 340, 60, 40));
        var b = Layout(("Box[0]", 0, 0, 400, 300), ("Box[0]/Box[0]", 44, 340, 60, 40));
        var blank = Frame(null);

        var past = Score(a, b, blank, blank);

        await Assert.That(past.Findings.Any(static f => f.Class == DiffClass.Layout)).IsTrue();
    }

    [Test]
    public async Task A_container_that_only_grew_is_no_layout_difference_until_what_it_holds_moves()
    {
        (string, int, int, int, int)[] Tree(int width, int childX) =>
            [
                ("Box[0]", 0, 0, 400, 300),
                ("Box[0]/Grid[0]", 40, 40, width, 40),
                ("Box[0]/Grid[0]/Box[0]", childX, 40, 30, 20),
                ("Box[0]/Box[1]", 120, 40, 30, 20),
            ];
        var a = Layout(Tree(60, 40));
        Frame Drawn(int childX, byte sibling) =>
            Painted((childX, 40, 30, 20, 200), (120, 40, 30, 20, sibling));

        var grew = Layout(Tree(120, 40));
        var stayed = Score(a, grew, Drawn(40, 200), Drawn(40, 230));
        var carried = Layout(Tree(120, 60));
        var moved = Score(a, carried, Drawn(40, 200), Drawn(60, 230));

        await Assert.That(stayed.Findings.Any(static f => f.Class == DiffClass.Layout)).IsFalse();
        await Assert.That(moved.Findings.Any(static f => f.Class == DiffClass.Layout)).IsTrue();
    }

    [Test]
    public async Task Rows_of_a_list_scrolled_by_one_pair_by_what_they_say_not_by_their_place()
    {
        var a = Labelled(
            ("VirtualList[0]", 0, 0, 200, 100, null),
            ("VirtualList[0]/Text[0]", 0, 0, 60, 20, "Alpha"),
            ("VirtualList[0]/Text[1]", 0, 20, 60, 20, "Beta"),
            ("VirtualList[0]/Text[2]", 0, 40, 60, 20, "Gamma")
        );
        var b = Labelled(
            ("VirtualList[0]", 0, 0, 200, 100, null),
            ("VirtualList[0]/Box[0]/Text[0]", 0, 0, 60, 20, "Beta"),
            ("VirtualList[0]/Box[1]/Text[0]", 0, 20, 60, 20, "Gamma"),
            ("VirtualList[0]/Box[2]/Text[0]", 0, 40, 60, 20, "Delta")
        );

        await Assert.That(Findings(a, b).Any(static f => f.Aspect == Aspect.TextString)).IsFalse();
    }

    [Test]
    public async Task A_text_only_one_tree_lists_is_missing_only_where_its_ink_is_not_drawn_alike()
    {
        var a = Labelled(
            ("Box[0]", 0, 0, 400, 300, null),
            ("Box[0]/Box[0]", 40, 40, 120, 30, null),
            ("Box[0]/Box[0]/Text#placeholder", 50, 45, 60, 20, "Enter")
        );
        var b = Labelled(
            ("Box[0]", 0, 0, 400, 300, null),
            ("Box[0]/Box[0]", 40, 40, 120, 30, null)
        );
        var options = new RunOptions("A", "B", Tolerances.FromEmbeddedNoise());

        bool Missing(Frame drawnInB) =>
            Score(a, b, Ink(), drawnInB, options)
                .Findings.Any(static f => f.Class == DiffClass.Missing);

        var smoothedApart = Ink();
        smoothedApart.Rgb.AsSpan((50 * 400 + 54) * 3, 3).Fill(150);

        await Assert.That(Missing(smoothedApart)).IsFalse();
        await Assert.That(Missing(Painted())).IsTrue();
    }

    [Test]
    public async Task A_cut_frame_sits_at_its_dumps_crop()
    {
        var a = Cropped(("Box[0]", 200, 100, 100, 100), ("Box[0]/Box[0]", 220, 120, 30, 20));
        var b = Cropped(("Box[0]", 200, 100, 100, 100), ("Box[0]/Box[0]", 224, 120, 30, 20));
        var cut = (byte[] rgb) => new Frame(100, 100, rgb);

        var drawn = Score(a, b, cut(Box(20, 20)), cut(Box(24, 20)));

        await Assert.That(drawn.Findings.Any(static f => f.Class == DiffClass.Layout)).IsTrue();
    }

    [Test]
    public async Task An_element_past_the_narrower_frames_edge_is_missing_not_dropped_for_want_of_pixels()
    {
        var a = LayoutFile.Parse(
            Json(
                [("Box[0]", 0, 0, 400, 300, null), ("Box[0]/Canvas#kept", 20, 40, 40, 40, null)],
                crop: ""","crop":{"x":0,"y":0,"width":300,"height":300}"""
            )
        );
        var b = Layout(
            ("Box[0]", 0, 0, 400, 300),
            ("Box[0]/Canvas#kept", 20, 40, 40, 40),
            ("Box[0]/Canvas#added", 340, 40, 40, 40)
        );
        var cut = Painted((20, 40, 40, 40, 200)).Cut(0, 0, 300, 300);

        var drawn = Score(a, b, cut, Painted((20, 40, 40, 40, 200), (340, 40, 40, 40, 200)));

        await Assert
            .That(drawn.Findings.Select(static f => (f.Class, f.Element)))
            .Contains((DiffClass.Missing, "Box[0]/Canvas#added"));
    }

    [Test]
    public async Task A_box_its_transform_alone_moves_is_a_layout_difference_where_it_draws()
    {
        CaptureLayout Moved(int x) =>
            Placed(
                ("Box[0]", 0, 0, 400, 300, ""),
                ("Box[0]/Box[0]", 40, 40, 60, 40, $$""","transform":[1,0,0,1,{{x}},100]""")
            );
        var (a, b) = (Moved(200), Moved(204));

        var drawn = Score(a, b, Frame((240, 140, 60, 40)), Frame((244, 140, 60, 40)));

        await Assert
            .That(drawn.Findings.Select(static f => f.Class))
            .IsEquivalentTo([DiffClass.Layout]);
    }

    [Test]
    public async Task A_row_clipped_out_of_sight_leaves_what_is_painted_over_its_box_to_its_painter()
    {
        const string OutOfSight = ""","visible":{"x":0,"y":0,"width":0,"height":0}""";
        CaptureLayout List(int rowY) =>
            Placed(
                ("Box[0]", 0, 0, 400, 300, ""),
                ("Box[0]/Box#header", 0, 0, 400, 40, ""),
                ("Box[0]/VirtualList[1]", 0, 40, 400, 260, ""),
                ("Box[0]/VirtualList[1]/Canvas[0]", 10, rowY, 80, 20, OutOfSight)
            );

        var changed = Score(
            List(10),
            List(14),
            Painted((0, 0, 400, 40, 100)),
            Painted((0, 0, 400, 40, 100), (10, 14, 80, 16, 160))
        );

        await Assert
            .That(changed.Findings.Select(static f => (f.Class, f.Element)))
            .IsEquivalentTo([(DiffClass.NonText, "Box[0]/Box#header")]);
    }

    [Test]
    public async Task A_partly_clipped_element_explains_only_the_pixels_it_shows()
    {
        CaptureLayout List(int rowY) =>
            Placed(
                ("Box[0]", 0, 0, 400, 300, ""),
                ("Box[0]/Box#header", 0, 0, 400, 40, ""),
                ("Box[0]/VirtualList[1]", 0, 40, 400, 260, ""),
                (
                    "Box[0]/VirtualList[1]/Canvas[0]",
                    10,
                    rowY,
                    80,
                    40,
                    $$""","visible":{"x":10,"y":40,"width":80,"height":{{rowY}}}"""
                )
            );

        var changed = Score(
            List(20),
            List(24),
            Painted((0, 0, 400, 40, 100), (10, 40, 80, 20, 200)),
            Painted((0, 0, 400, 40, 100), (10, 24, 80, 12, 160), (10, 40, 80, 24, 200))
        );

        await Assert
            .That(changed.Findings.Select(static f => (f.Class, f.Element)))
            .IsEquivalentTo([
                (DiffClass.Layout, "Box[0]/VirtualList[1]/Canvas[0]"),
                (DiffClass.NonText, "Box[0]/Box#header"),
            ]);
    }

    static RouteResult Score(
        CaptureLayout a,
        CaptureLayout b,
        Frame inA,
        Frame inB,
        RunOptions? options = null
    ) =>
        RouteCompare.Score(
            new RoutePair("desktop", "probe", "probe", null, null, null, null),
            a,
            b,
            PlacedFrame.Place(inA, a),
            PlacedFrame.Place(inB, b),
            options ?? new RunOptions("A", "B", Tolerances.Zero)
        );

    static List<Finding> Findings(CaptureLayout a, CaptureLayout b)
    {
        var pairing = new Pairing();
        var root = pairing.Run(a.Root, b.Root);
        return LayoutScore.Run(root, pairing, new ViewSpace(a.Root, b.Root), Tolerances.Zero);
    }

    static Frame Ink()
    {
        var frame = Painted();
        for (var stroke = 0; stroke < 6; stroke++)
        for (var row = 48; row < 62; row++)
            frame.Rgb.AsSpan((row * 400 + 54 + stroke * 8) * 3, 3 * 3).Fill(220);
        return frame;
    }

    static Frame Painted(params (int X, int Y, int W, int H, byte Value)[] boxes)
    {
        var rgb = new byte[400 * 300 * 3];
        foreach (var (x, y, w, h, value) in boxes)
        {
            for (var row = y; row < y + h; row++)
                rgb.AsSpan((row * 400 + x) * 3, w * 3).Fill(value);
        }
        return new Frame(400, 300, rgb);
    }

    static Frame Frame((int X, int Y, int W, int H)? box) =>
        box is var (x, y, w, h) ? Painted((x, y, w, h, 200)) : Painted();

    static byte[] Box(int x, int y)
    {
        var rgb = new byte[100 * 100 * 3];
        for (var row = y; row < y + 20; row++)
            rgb.AsSpan((row * 100 + x) * 3, 30 * 3).Fill(200);
        return rgb;
    }

    static CaptureLayout Layout(params (string Path, int X, int Y, int W, int H)[] nodes) =>
        Labelled([.. nodes.Select(static n => (n.Path, n.X, n.Y, n.W, n.H, (string?)null))]);

    static CaptureLayout Labelled(
        params (string Path, int X, int Y, int W, int H, string? Text)[] nodes
    ) => LayoutFile.Parse(Json(nodes, crop: ""));

    static CaptureLayout Cropped(params (string Path, int X, int Y, int W, int H)[] nodes) =>
        LayoutFile.Parse(
            Json(
                [.. nodes.Select(static n => (n.Path, n.X, n.Y, n.W, n.H, (string?)null))],
                crop: ""","crop":{"x":200,"y":100,"width":100,"height":100}"""
            )
        );

    static CaptureLayout Placed(
        params (string Path, int X, int Y, int W, int H, string Drawn)[] nodes
    )
    {
        var lines = nodes.Select(static n =>
            $$"""{"path":"{{n.Path}}","x":{{n.X}},"y":{{n.Y}},"width":{{n.W}},"height":{{n.H}}{{n.Drawn}}}"""
        );
        return LayoutFile.Parse(
            $$"""{"view":{"width":400,"height":300,"scale":1},"nodes":[{{string.Join(',', lines)}}],"consume":[]}"""
        );
    }

    static string Json((string Path, int X, int Y, int W, int H, string? Text)[] nodes, string crop)
    {
        var lines = nodes.Select(static n =>
            $$"""{"path":"{{n.Path}}","x":{{n.X}},"y":{{n.Y}},"width":{{n.W}},"height":{{n.H}}{{(
                n.Text is null ? "" : $",\"text\":\"{n.Text}\""
            )}}}"""
        );
        return $$"""{"view":{"width":400,"height":300,"scale":1}{{crop}},"nodes":[{{string.Join(',', lines)}}],"consume":[]}""";
    }
}
