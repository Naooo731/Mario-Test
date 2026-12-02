using UnityEngine;

// Stage definitions. Each map row is one block high; the first row is the top (y10), the last is y1.
// Ground (y0 and y-1) is generated everywhere except in Pits.
//
// Legend:
//   #  solid block          B  brick (breaks when big)     ?  question block (coin)
//   M  question block (mushroom)                           P  pipe
//   H  piranha plant (place on top of a pipe)              C  coin
//   G  goomba     K  koopa     W  boss                     X  fire bar
//   =  platform moving left/right   ^  platform moving up/down
//   F  flag pole (the topmost F is the goal)
public class StageData
{
    public string Name;
    public string Title;        // shown on the stage intro banner
    public string[] Map;
    public int[][] Pits;        // inclusive column ranges with no ground
    public Color Sky;
    public Color Ground;
    public int TimeLimit;
    public bool Lava;           // pits are filled with lava
    public bool Outdoor;        // draw hills and clouds

    public int Width
    {
        get
        {
            int w = 0;
            foreach (var row in Map) w = Mathf.Max(w, row.Length);
            return w;
        }
    }

    public static readonly StageData[] All =
    {
        new StageData
        {
            Name = "1-1",
            Title = "Green Meadow",
            Sky = new Color(0.36f, 0.6f, 1f),
            Ground = new Color(0.55f, 0.35f, 0.15f),
            TimeLimit = 300,
            Outdoor = true,
            Pits = new[] { new[] { 12, 13 }, new[] { 28, 29 }, new[] { 44, 45 } },
            Map = new[]
            {
                "",
                "",
                "                  ?   ?   ?            CCCCC                ",
                "                              BBBB                      F  ",
                "          C C C                ?                        F  ",
                "                                                        F  ",
                "        BMBB                                            F  ",
                "                                  H                     F  ",
                "                     P            P                     F  ",
                "                 G   P     G      P      K      G       F  ",
            },
        },
        new StageData
        {
            Name = "1-2",
            Title = "Crystal Cavern",
            Sky = new Color(0.02f, 0.02f, 0.05f),
            Ground = new Color(0.2f, 0.35f, 0.55f),
            TimeLimit = 300,
            Pits = new[] { new[] { 20, 21 }, new[] { 41, 42 } },
            Map = new[]
            {
                "##########################################################",
                "",
                "",
                "      BBBBBBBBBBBB          BBBBBBMBBB",
                "",
                "                    C C C                           F",
                "        C C C                                       F",
                "                  ##        K                  #    F",
                "                 ###      ###       G   G     ##    F",
                "            ##  ####  K  ####    P           ###    F",
            },
        },
        new StageData
        {
            Name = "1-3",
            Title = "Sky High",
            Sky = new Color(0.55f, 0.75f, 1f),
            Ground = new Color(0.45f, 0.3f, 0.15f),
            TimeLimit = 250,
            Outdoor = true,
            Pits = new[] { new[] { 10, 16 }, new[] { 21, 30 }, new[] { 36, 46 } },
            Map = new[]
            {
                "",
                "",
                "                         C C C",
                "",
                "                                      CCCC",
                "            ===                                        F",
                "                                    ===                F",
                "                  K     ====              ^^           F",
                "        ##        ##            ##                     F",
                "        ##        ##            ##G                    F",
            },
        },
        new StageData
        {
            Name = "1-4",
            Title = "Ember Castle",
            Sky = new Color(0.05f, 0.02f, 0.02f),
            Ground = new Color(0.45f, 0.45f, 0.5f),
            TimeLimit = 300,
            Lava = true,
            Pits = new[] { new[] { 14, 16 }, new[] { 30, 33 } },
            Map = new[]
            {
                "############################################################",
                "",
                "",
                "",
                "                        X",
                "                                                          F",
                "             ===             ====                         F",
                "         X                          ###                   F",
                "      ###                 ###     ####    W               F",
                "     ####           G    ####    #####                    F",
            },
        },
    };
}
