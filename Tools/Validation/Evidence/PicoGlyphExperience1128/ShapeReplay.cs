using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using NarutoVR.SealCombat.Rpg;

class Program
{
    static Vector2[][] Template(string name)
    {
        var shape = new List<List<Vector2>>();
        foreach (var line in File.ReadLines($"Assets/Art/Glyphs/{name}.asset"))
        {
            if (line.Trim()=="- points:") shape.Add(new());
            var m=Regex.Match(line, @"^-?\s*- \{x: (-?[\d.]+), y: (-?[\d.]+)\}");
            if(m.Success) shape.Last().Add(new Vector2(float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),float.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture)));
        }
        return shape.Select(s=>s.ToArray()).ToArray();
    }

    static void Main()
    {
        var shape=Template("Passage");
        var centered=shape.Select(s=>s.Select(v=>new Vector2(v.x,v.y+.025f)*(.22f/1.35f)).ToArray()).ToArray();
        var raw=JsonDocument.Parse(File.ReadAllText("Tools/Validation/Evidence/PicoGlyphExperience1128/last-story.json")).RootElement;
        var strokes=raw.GetProperty("points").EnumerateArray().GroupBy(p=>p.GetProperty("strokeIndex").GetInt32()).Select(g=>g.Select(p=>p.GetProperty("boardPosition")).Select(p=>new Vector2(p.GetProperty("x").GetSingle(),p.GetProperty("y").GetSingle())).ToArray()).ToList();
        void Case(string label,IReadOnlyList<Vector2[]> s) => Console.WriteLine($"{label}\t{GlyphRecognizer.Similarity(s,shape):F6}");
        Case("raw failure",strokes);
        Case("record plus drawn ideal inner",strokes.Append(centered[1]).ToArray());
        Case("template",centered);
        foreach(int rate in new[]{2,6,18}) foreach(float error in new[]{0f,.003f,.006f,.012f})
        {
            var rng=new System.Random(123);
            var sampled=centered.Select(s=>s.Skip(1).SelectMany((pt,i)=>Enumerable.Range(0,rate).Select(n=>Vector2.Lerp(s[i],pt,n/(float)rate)+new Vector2((float)(rng.NextDouble()*2-1),(float)(rng.NextDouble()*2-1))*error)).Append(s.Last()).ToArray()).ToArray();
            Case($"segments={rate} jitterMeters={error:F3}",sampled);
        }
        Case("only inner",new[]{centered[1]});
        var active=JsonDocument.Parse(File.ReadAllText("Tools/Validation/Evidence/PicoGlyphExperience1128/last-active.json")).RootElement;
        var activeStrokes=active.GetProperty("points").EnumerateArray().GroupBy(p=>p.GetProperty("strokeIndex").GetInt32()).Select(g=>g.Select(p=>p.GetProperty("boardPosition")).Select(p=>new Vector2(p.GetProperty("x").GetSingle(),p.GetProperty("y").GetSingle())).ToArray()).ToArray();
        Console.WriteLine($"active sample vs Qianjun\t{GlyphRecognizer.Similarity(activeStrokes,Template("Qianjun")):F6}");
        Case("active sample vs Passage",activeStrokes);
    }
}

