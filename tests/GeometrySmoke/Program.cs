using static SlimeCorralSpawn.SceneBuilder.Csg;

Malla Box(double x, double h)
{
    var p = new List<V3>();
    foreach (int z in new[] {-1,1})
        foreach (int y in new[] {-1,1})
            foreach (int dx in new[] {-1,1}) p.Add(new V3(x + dx*h, y*h, z*h));
    return new Malla { P = p.ToArray(), T = new[] {
        0,2,3,0,3,1, 4,5,7,4,7,6, 0,4,6,0,6,2, 1,3,7,1,7,5,
        0,1,5,0,5,4, 2,6,7,2,7,3 } };
}

Malla Cylinder(int steps)
{
    var p = new List<V3>{new V3(0,0,-2), new V3(0,0,2)};
    var t = new List<int>();
    for(int i=0;i<steps;i++)
    {
        double a = i*2*Math.PI/steps;
        foreach(var z in new[]{-2,2}) p.Add(new V3(.5*Math.Cos(a),.5*Math.Sin(a),z));
        int b=2+i*2, c=2+((i+1)%steps)*2;
        t.AddRange(new[]{0,c,b,1,b+1,c+1,b,c,c+1,b,c+1,b+1});
    }
    return new Malla { P=p.ToArray(), T=t.ToArray() };
}

void Check(Malla a, Malla b, double expected)
{
    var m = Combinar(a,b,Op.Restar,1e-5,out var error) ?? throw new Exception(error);
    double volume=0;
    for(int t=0;t<m.T.Length;t+=3)
        volume+=V3.Dot(m.P[m.T[t]],V3.Cross(m.P[m.T[t+1]],m.P[m.T[t+2]]))/6;
    var result=Finalizar(m,1e-5,out error) ?? throw new Exception(error);
    Console.WriteLine($"{a.Triangulos} - {b.Triangulos} -> {result.Triangulos}, volume {volume:F6}");
    if(Math.Abs(volume-expected)>.0001) throw new Exception("Unexpected volume");
}

Check(Box(0,1), Box(0,.5), 7);
Check(Box(0,1), Box(1,1), 4);
Check(Box(0,1), Box(1,.5), 7.5);
const int n=384;
Check(Box(0,1), Cylinder(n), 8-n*.25*Math.Sin(2*Math.PI/n));
if (Combinar(Box(0,1),Box(4,1),Op.Restar,1e-5,out var why)!=null || why!=NoContact) throw new Exception("Disjoint solids");
