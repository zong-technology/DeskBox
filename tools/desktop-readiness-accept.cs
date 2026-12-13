using System;
using DeskBox.Native;

// Pure event sequences. No window, preference or process is changed by this test.
internal static class DesktopReadinessAccept
{
    private static int checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        checks++;
        Console.WriteLine("PASS desktop readiness: " + label);
    }

    private static ExplorerViewReadiness Replacement()
    {
        var view = new ExplorerViewReadiness();
        view.NewView(101, 0);
        if (!view.Observe(true, true, 0)) throw new InvalidOperationException("Initial view not accepted.");
        view.Acquired(101);
        view.NewView(0, 350);
        if (view.Pending) throw new InvalidOperationException("Missing shell was treated as a view.");
        view.NewView(202, 700);
        return view;
    }

    public static void Main()
    {
        var view = new ExplorerViewReadiness();
        view.NewView(101, 0);
        Check(!view.Observe(false, true, 0) && !view.Observe(true, true, 350) && !view.Pending,
            "a pre-hidden original stays outside the lease even if shown later");
        view.NewView(102, 700);
        Check(view.Observe(true, true, 700) && !view.Pending, "original visible view is considered exactly once");
        view.Acquired(102);
        view.Released(102);
        view.NewView(0, 1050);
        view.NewView(102, 1400);
        Check(!view.Pending && !view.Observe(true, true, 1400), "a manual reveal survives a transient window gap");

        view = Replacement();
        Check(!view.Observe(false, true, 700) && !view.Observe(false, true, 1050) && view.Pending,
            "delayed replacement is not claimed while invisible");
        Check(!view.Observe(true, true, 1400) && !view.Observe(false, true, 1750) && !view.Observe(true, true, 2100),
            "intermittent visibility does not qualify");
        Check(view.Observe(true, true, 2450) && !view.Observe(true, true, 2800),
            "two consecutive visible samples qualify once");
        view.Acquired(202);
        view.NewView(303, 3150);
        Check(!view.Observe(true, true, 3150) && view.Observe(true, true, 3500),
            "direct shell replacement without an empty sample also waits");

        view = Replacement();
        view.Observe(true, true, 700);
        view.NewView(202, 1050);
        Check(!view.Observe(true, true, 1050) && view.Observe(true, true, 1400),
            "a different window cannot reuse an earlier visibility sample");
        foreach (bool? preference in new bool?[] { false, null })
        {
            view = Replacement();
            view.Observe(true, true, 700);
            Check(!view.Observe(true, preference, 1050) && !view.Pending && !view.Observe(true, true, 1400),
                preference == false ? "hidden preference stops the request" : "unreadable preference stops the request");
        }
        view = Replacement();
        Check(!view.Observe(true, true, 5600) && !view.Observe(true, true, 5701) && !view.Pending,
            "a late second sample cannot extend the five-second window");
        Console.WriteLine("PASS " + checks + " deterministic desktop readiness checks");
    }
}
