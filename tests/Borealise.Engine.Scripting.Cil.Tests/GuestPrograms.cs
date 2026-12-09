// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>Programs whose <c>Program.Run()</c> must give the same result interpreted as compiled.</summary>
internal static class GuestPrograms
{
    public static readonly Dictionary<string, string> All = new()
    {
        ["recursion"] = """
            public static class Program
            {
                static int Fib(int n) => n < 2 ? n : Fib(n - 1) + Fib(n - 2);
                public static int Run() => Fib(18);
            }
            """,
        ["integers"] = """
            public static class Program
            {
                public static long Run()
                {
                    long sum = 0;
                    for (int i = 0; i < 3000; i++) { sum += (long)i * i * i; sum ^= sum >> 7; }
                    int wrap = int.MaxValue; wrap += 10;
                    uint u = 0xDEADBEEF; u = (u >> 3) ^ (u << 5) | (uint)(-(int)u >> 2);
                    ulong big = ulong.MaxValue / 3; big *= 5;
                    int neg = -17;
                    return sum + wrap + u + (long)(big % 1000003) + neg / 5 + neg % 5 + (neg >> 1) + (int)((uint)neg >> 28) + (u > 0x80000000u ? 1 : 2);
                }
            }
            """,
        ["floats"] = """
            using System;
            public static class Program
            {
                public static double Run()
                {
                    double d = 0;
                    for (int i = 1; i < 200; i++) d += Math.Sqrt(i) / i - Math.Sin(i) * Math.Cos(i * 0.5);
                    float f = 1.1f;
                    for (int i = 0; i < 50; i++) f = f * 1.01f + 0.001f;
                    double nan = 0.0 / 0.0;
                    return d + f + (nan == nan ? 1 : 0) + (nan != nan ? 10 : 0) + (double.IsNaN(nan) ? 100 : 0) + Math.Floor(-2.5) + Math.Round(2.5) + 7.0 % 2.5;
                }
            }
            """,
        ["conversions"] = """
            public static class Program
            {
                public static string Run()
                {
                    double huge = 1e20, tiny = -1e30, frac = -3.99;
                    int i = 300, wide = 70000; long l = -1; double nan = double.NaN;
                    return (int)huge + "," + (long)tiny + "," + (int)frac + "," + (byte)i + "," + (sbyte)200.ToString().Length + ","
                        + (sbyte)i + "," + (ushort)l + "," + (uint)l + "," + (ulong)l + "," + (char)65 + "," + (float)0.1 + "," + (double)(float)0.1 + ","
                        + (int)(uint)l + "," + (long)(uint)l + "," + (double)ulong.MaxValue + "," + (int)nan + "," + (short)wide + "," + 1.5f + "," + true;
                }
            }
            """,
        ["strings"] = """
            public static class Program
            {
                public static string Run()
                {
                    string s = "";
                    for (int i = 0; i < 12; i++) s += i;
                    string word = "Borealise";
                    string shifted = "";
                    foreach (char c in word) shifted += (char)(c + 1);
                    return s.Length + ":" + s.Substring(3, 4) + ":" + word.ToUpperInvariant() + ":" + shifted + ":" + word.IndexOf('e') + ":"
                        + word.Contains("ali") + ":" + word.StartsWith("Bor") + ":" + word.Replace("e", "3") + ":" + (word == "Bore" + "alise") + ":"
                        + string.IsNullOrEmpty("") + ":" + "  x ".Trim() + ":" + word[2] + ":" + string.Join("-", new[] { "a", "b", "c" }) + ":" + "7".PadLeft(3);
                }
            }
            """,
        ["classes"] = """
            public interface IShape { double Area(); string Name { get; } }
            public abstract class Shape : IShape
            {
                public abstract double Area();
                public virtual string Name => "shape";
                public override string ToString() => Name + "=" + Area();
            }
            public sealed class Square : Shape
            {
                private readonly double _side;
                public Square(double side) { _side = side; }
                public override double Area() => _side * _side;
                public override string Name => "square";
            }
            public class Circle : Shape
            {
                public double Radius;
                public Circle(double radius) { Radius = radius; }
                public override double Area() => 3 * Radius * Radius;
            }
            public class Ring : Circle
            {
                public Ring() : base(2) { }
                public override double Area() => base.Area() - 1;
                public override string Name => "ring:" + base.Name;
            }
            public static class Program
            {
                public static string Run()
                {
                    IShape[] shapes = { new Square(2), new Circle(1), new Ring(), new Square(3) };
                    string result = "";
                    double total = 0;
                    foreach (var shape in shapes) { total += shape.Area(); result += shape + "," + shape.Name + ";"; }
                    object first = shapes[2];
                    result += first is Circle c ? "circle " + c.Radius : "other";
                    result += (first as Square) == null;
                    return result + total;
                }
            }
            """,
        ["structs"] = """
            public struct Vec
            {
                public int X, Y;
                public Vec(int x, int y) { X = x; Y = y; }
                public Vec Add(Vec other) => new Vec(X + other.X, Y + other.Y);
                public void Scale(int k) { X *= k; Y *= k; }
                public override string ToString() => "(" + X + "," + Y + ")";
            }
            public struct Line { public Vec From; public Vec To; }
            public static class Program
            {
                static void Bump(ref Vec v) => v.X += 1000;
                public static string Run()
                {
                    var a = new Vec(1, 2);
                    var b = a; b.Scale(3);
                    var c = a.Add(b);
                    var arr = new Vec[3];
                    arr[1] = c; arr[1].X = 100;
                    var d = arr[1]; d.Y = -5;
                    object boxed = c;
                    var e = (Vec)boxed; e.X = 7;
                    var line = new Line { From = a, To = c };
                    var copy = line; copy.To.Y = 99;
                    Bump(ref line.From);
                    Bump(ref arr[0]);
                    return a.ToString() + b + c + arr[1] + d + boxed + e + line.From + line.To + copy.To + arr[0] + default(Vec) + boxed.Equals(c) + a.Equals(b);
                }
            }
            """,
        ["statics"] = """
            public static class Table
            {
                public static readonly int[] Squares = Build();
                public static int Built;
                static int[] Build() { Built++; var t = new int[10]; for (int i = 0; i < t.Length; i++) t[i] = i * i; return t; }
            }
            public static class Program
            {
                static int calls;
                static int Next() => ++calls;
                public static int Run() { int s = 0; for (int i = 0; i < 10; i++) s += Table.Squares[i] * Next(); return s + Table.Built * 1000 + calls; }
            }
            """,
        ["enums and switches"] = """
            public enum Color : byte { Red, Green = 5, Blue }
            public static class Program
            {
                static string Name(string key)
                {
                    switch (key)
                    {
                        case "alpha": return "A"; case "beta": return "B"; case "gamma": return "G"; case "delta": return "D";
                        case "epsilon": return "E"; case "zeta": return "Z"; case "eta": return "H"; case "theta": return "T";
                        default: return "?";
                    }
                }
                static int Pick(int n) => n switch { 0 => 10, 1 => 11, 2 => 12, 3 => 13, 4 => 14, _ => -1 };
                public static string Run()
                {
                    var c = Color.Blue;
                    c++;
                    string r = "" + (int)c + (byte)Color.Green + (c == (Color)7);
                    for (int i = -1; i < 6; i++) r += Pick(i);
                    return r + Name("gamma") + Name("theta") + Name("omega") + Name("eta");
                }
            }
            """,
        ["array initializers"] = """
            public static class Program
            {
                public static long Run()
                {
                    int[] primes = { 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37 };
                    long[] longs = { 1L << 40, -5, 7, 9, 11, 13 };
                    double[] doubles = { 0.5, 1.25, -2.75, 3, 4, 5 };
                    byte[] bytes = { 200, 1, 2, 3, 4, 5, 6, 7, 8, 9 };
                    char[] chars = { 'h', 'e', 'l', 'l', 'o', '!', '?' };
                    bool[] flags = { true, false, true, true, false, true, false, false };
                    long sum = 0;
                    foreach (var p in primes) sum += p;
                    foreach (var l in longs) sum += l;
                    foreach (var d in doubles) sum += (long)(d * 4);
                    foreach (var b in bytes) sum += b;
                    foreach (var c in chars) sum += c;
                    foreach (var f in flags) sum += f ? 1 : 0;
                    return sum + primes.Length + new string[3].Length;
                }
            }
            """,
        ["references"] = """
            public class Box { public int Value; }
            public static class Program
            {
                static void Swap(ref int a, ref int b) { int t = a; a = b; b = t; }
                static bool TryHalf(int n, out int half) { half = n / 2; return n % 2 == 0; }
                static void Fill(int[] array, int value) { for (int i = 0; i < array.Length; i++) array[i] = value + i; }
                public static int Run()
                {
                    int x = 1, y = 2;
                    Swap(ref x, ref y);
                    var data = new int[5];
                    Fill(data, 10);
                    Swap(ref data[0], ref data[4]);
                    var box = new Box { Value = 5 };
                    Swap(ref box.Value, ref x);
                    ref int slot = ref data[2];
                    slot = 77;
                    int r = TryHalf(9, out var h1) ? 1 : 0;
                    r += TryHalf(10, out var h2) ? 10 : 0;
                    return x * 1000 + y * 100 + data[0] + data[2] + data[4] + box.Value + h1 + h2 + r;
                }
            }
            """,
        ["algorithms"] = """
            public class Node { public int Value; public Node? Next; public Node(int value, Node? next) { Value = value; Next = next; } }
            public static class Program
            {
                static void Sort(int[] a)
                {
                    for (int i = 1; i < a.Length; i++)
                    {
                        int key = a[i], j = i - 1;
                        while (j >= 0 && a[j] > key) { a[j + 1] = a[j]; j--; }
                        a[j + 1] = key;
                    }
                }
                static int Search(int[] a, int value)
                {
                    int lo = 0, hi = a.Length - 1;
                    while (lo <= hi) { int mid = (lo + hi) >> 1; if (a[mid] == value) return mid; if (a[mid] < value) lo = mid + 1; else hi = mid - 1; }
                    return ~lo;
                }
                public static string Run()
                {
                    var a = new int[64];
                    uint seed = 12345;
                    for (int i = 0; i < a.Length; i++) { seed = seed * 1103515245 + 12345; a[i] = (int)(seed >> 16) % 1000; }
                    Sort(a);
                    Node? list = null;
                    for (int i = 0; i < 10; i++) list = new Node(i * i, list);
                    int total = 0;
                    for (var n = list; n != null; n = n.Next) total += n.Value;
                    return a[0] + "," + a[63] + "," + Search(a, a[40]) + "," + Search(a, 1001) + "," + total;
                }
            }
            """,
        ["equality"] = """
            public sealed class Money
            {
                public readonly long Cents;
                public Money(long cents) { Cents = cents; }
                public override bool Equals(object? obj) => obj is Money other && other.Cents == Cents;
                public override int GetHashCode() => (int)Cents;
            }
            public static class Program
            {
                public static string Run()
                {
                    var a = new Money(150); var b = new Money(150); var c = new Money(5);
                    object o = 42, p = 42;
                    return "" + a.Equals(b) + Equals(a, c) + ReferenceEquals(a, b) + (a == b) + a.GetHashCode() + o.Equals(p) + (o == p) + Equals(null, null) + "x".Equals("x");
                }
            }
            """,
        ["properties and interfaces"] = """
            public interface ICounter { int Count { get; } void Add(int n); }
            public interface INamed { string Name { get; } }
            public class Counter : ICounter, INamed
            {
                public int Count { get; private set; }
                public string Name { get; init; } = "counter";
                public void Add(int n) => Count += n;
                string INamed.Name => "explicit " + Name;
            }
            public class Doubler : Counter { public new void Add(int n) => base.Add(n * 2); }
            public static class Program
            {
                public static string Run()
                {
                    var c = new Counter { Name = "c1" };
                    ICounter ic = c; ic.Add(5); c.Add(1);
                    var d = new Doubler(); d.Add(3); ((ICounter)d).Add(3);
                    INamed n = c;
                    return c.Count + "," + d.Count + "," + n.Name + "," + c.Name;
                }
            }
            """,
        ["exceptions"] = """
            using System;
            public class GameOver : InvalidOperationException
            {
                public int Score;
                public GameOver(int score) : base("over at " + score) { Score = score; }
                public override string Message => "game " + base.Message;
            }
            public class Door : IDisposable
            {
                public static string Log = "";
                string name;
                public Door(string name) { this.name = name; Log += "open " + name + ";"; }
                public void Dispose() => Log += "close " + name + ";";
            }
            public static class Program
            {
                static string log = "";
                static int Divide(int a, int b) { try { return a / b; } finally { log += "div;"; } }
                static void Deep(int n) { if (n == 0) throw new GameOver(42); try { Deep(n - 1); } finally { log += n; } }
                static int Filtered(int code)
                {
                    try { throw new ArgumentException("bad", "code" + code); }
                    catch (ArgumentException e) when (code > 1) { return 1; }
                    catch (ArgumentException e) { return e.ParamName == null ? 2 : 3; }
                }
                static string Kind(Exception e) => e switch
                {
                    DivideByZeroException => "div0",
                    NullReferenceException => "null",
                    IndexOutOfRangeException => "index",
                    InvalidCastException => "cast",
                    OverflowException => "overflow",
                    GameOver g => "over" + g.Score,
                    ArithmeticException => "arith",
                    _ => "other",
                };
                public static string Run()
                {
                    try { Divide(1, 0); } catch (DivideByZeroException e) { log += Kind(e) + ";"; }
                    try { Deep(3); } catch (GameOver e) { log += e.Message + ";" + Kind(e) + ";"; }
                    string s = null; int[] a = new int[2]; object o = "x";
                    try { log += s.Length; } catch (Exception e) { log += Kind(e) + ";"; }
                    try { a[5] = 1; } catch (Exception e) { log += Kind(e) + ";"; }
                    try { log += (int)o; } catch (Exception e) { log += Kind(e) + ";"; }
                    try { int big = int.MaxValue; log += checked(big + 1); } catch (Exception e) { log += Kind(e) + ";"; }
                    log += Filtered(2) + "" + Filtered(0) + ";";
                    using (var d = new Door("a")) using (var e = new Door("b")) { log += "inside;"; }
                    try { using (new Door("c")) throw new NotSupportedException(); } catch (NotSupportedException) { log += "ns;"; }
                    try
                    {
                        try { throw new FormatException("inner"); }
                        catch (FormatException e) { throw new InvalidOperationException("outer", e); }
                    }
                    catch (InvalidOperationException e) { log += e.Message + "<" + e.InnerException.Message + ";"; }
                    try { try { throw new GameOver(7); } catch { log += "re;"; throw; } } catch (GameOver e) { log += e.Score + ";"; }
                    object gate = new object();
                    lock (gate) { log += "locked;"; }
                    for (int i = 0; i < 3; i++) { try { if (i == 1) continue; log += i; } finally { log += "f"; } }
                    log += new Exception().Message.Length > 0 ? "msg;" : "nomsg;";
                    return log + Door.Log;
                }
            }
            """,
        ["generics"] = """
            public interface IShape<T> { T Area(); string Name { get; } }
            public struct Pair<TFirst, TSecond>
            {
                public TFirst First; public TSecond Second;
                public Pair(TFirst first, TSecond second) { First = first; Second = second; }
                public Pair<TSecond, TFirst> Swap() => new Pair<TSecond, TFirst>(Second, First);
                public override string ToString() => "(" + First + ", " + Second + ")";
            }
            public class Box<T>
            {
                public static int Made;
                public T Value;
                public Box(T value) { Value = value; Made++; }
                public virtual string Show() => "Box " + Value;
                public TOut Map<TOut>(System.Func<T, TOut> f) => default;
            }
            public class LabelBox : Box<string> { public LabelBox() : base("label") { } public override string Show() => base.Show() + "!"; }
            public class Square : IShape<double> { public double Side; public double Area() => Side * Side; public string Name => "square"; }
            public class Stack<T>
            {
                T[] items = new T[2]; int count;
                public void Push(T item) { if (count == items.Length) { var bigger = new T[count * 2]; for (int i = 0; i < count; i++) bigger[i] = items[i]; items = bigger; } items[count++] = item; }
                public T Pop() => items[--count];
                public int Count => count;
                public class Node { public T Item; }
            }
            public static class Program
            {
                static T Max<T>(T a, T b) where T : System.IComparable<T> => a.CompareTo(b) >= 0 ? a : b;
                static void Swap<T>(ref T a, ref T b) { T t = a; a = b; b = t; }
                static string Describe<T>(T value) => value == null ? "null" : value.ToString() + ":" + (value is int ? "int" : value is string ? "string" : "other");
                static T Default<T>() => default(T);
                static bool Same<T>(T a, T b) where T : class => a == b;
                static object Boxed<T>(T value) => value;
                static TShape Largest<TShape, TArea>(TShape a, TShape b) where TShape : IShape<TArea> where TArea : System.IComparable<TArea> =>
                    a.Area().CompareTo(b.Area()) >= 0 ? a : b;
                static int Total<T>(Stack<T> stack) { int n = 0; while (stack.Count > 0) { stack.Pop(); n++; } return n; }
                public static string Run()
                {
                    var log = "";
                    var p = new Pair<int, string>(3, "three");
                    log += p + p.Swap().ToString() + ";";
                    var ints = new Box<int>(5); var strings = new Box<string>("s"); var again = new Box<int>(6);
                    log += Box<int>.Made + "," + Box<string>.Made + ";";
                    log += ints.Show() + strings.Show() + new LabelBox().Show() + ";";
                    log += Max(3, 9) + Max("pear", "apple") + Max(2.5, -1.0) + ";";
                    int x = 1, y = 2; Swap(ref x, ref y); log += x + "" + y + ";";
                    var a = new Pair<int, int>(1, 2); var b = new Pair<int, int>(3, 4); Swap(ref a, ref b); log += a.First + ";";
                    log += Describe(4) + Describe("four") + Describe<object>(null) + Describe(4.5) + ";";
                    log += Default<int>() + (Default<string>() == null ? "null" : "x") + Default<Pair<int, bool>>().Second + ";";
                    log += Same("a", "a") + ";" + Boxed(7).Equals(7) + Boxed(true) + Boxed('c') + ";";
                    var big = Largest<Square, double>(new Square { Side = 2 }, new Square { Side = 3 });
                    log += big.Side + big.Name + ";";
                    var stack = new Stack<string>(); for (int i = 0; i < 5; i++) stack.Push("i" + i);
                    log += stack.Pop() + Total(stack) + ";";
                    var node = new Stack<int>.Node { Item = 8 }; log += node.Item + ";";
                    object o = ints; log += (o is Box<int>) + "" + (o is Box<string>) + ";";
                    IShape<double> shape = big; log += shape.Area() + ";";
                    return log;
                }
            }
            """,
        ["delegates"] = """
            using System;
            public delegate int Combiner(int a, int b);
            public delegate T Maker<T>();
            public delegate void Bump(ref int value);
            public class Counter
            {
                public int Count;
                public event Action<int> Changed;
                public event EventHandlerLike Named;
                public void Add(int n) { Count += n; Changed?.Invoke(Count); Named?.Invoke("add"); }
                public virtual string Describe() => "counter " + Count;
            }
            public delegate void EventHandlerLike(string what);
            public class Loud : Counter { public override string Describe() => "LOUD " + Count; }
            public struct Point { public int X; public int Twice() => X * 2; }
            public static class Program
            {
                static string log = "";
                static int Add(int a, int b) => a + b;
                static int Apply(Func<int, int> f, int x) => f(x);
                static T Make<T>(Maker<T> maker) => maker();
                static Func<int, int> Adder(int n) => x => x + n;
                static void Twice(ref int v) => v *= 2;
                static void Log(int value) => log += "[" + value + "]";
                public static string Run()
                {
                    Combiner c = Add; log += c(2, 3) + ";";
                    c = (a, b) => a * b; log += c(2, 3) + ";";
                    int captured = 10;
                    Func<int> read = () => captured; captured = 11; log += read() + ";";
                    Action inc = () => captured++; inc(); inc(); log += captured + ";";
                    log += Apply(x => x * x, 7) + Apply(Adder(5), 1) + ";";
                    var adders = new Func<int, int>[3];
                    for (int i = 0; i < 3; i++) { int copy = i; adders[i] = x => x + copy * 100; }
                    log += adders[0](1) + adders[2](1) + ";";
                    log += Make(() => "made") + Make<int>(() => 42) + ";";
                    var counter = new Counter();
                    Action<int> logger = Log;
                    counter.Changed += logger;
                    counter.Changed += v => log += "<" + v + ">";
                    counter.Named += what => log += what;
                    counter.Add(3);
                    counter.Changed -= logger;
                    counter.Add(4);
                    log += ";";
                    Counter loud = new Loud { Count = 2 };
                    Func<string> describe = loud.Describe; log += describe() + ";";
                    Func<string> text = loud.ToString; log += text() + ";";
                    var point = new Point { X = 21 };
                    Func<int> twice = point.Twice; point.X = 1; log += twice() + ";";
                    Bump bump = Twice; int value = 4; bump(ref value); log += value + ";";
                    Func<int> multi = () => 1; multi += () => 2; log += multi() + ";";
                    Action a1 = inc, a2 = inc; log += (a1 == a2) + "" + (a1 == (Action)(() => { })) + ";";
                    Func<int, int> fact = null; fact = n => n <= 1 ? 1 : n * fact(n - 1); log += fact(10) + ";";
                    int Local(int n) => n + captured; log += Local(1) + ";";
                    Predicate<string> empty = string.IsNullOrEmpty; log += empty("") + "" + empty("x") + ";";
                    Comparison<int> backwards = (x, y) => y.CompareTo(x); log += backwards(1, 2) + ";";
                    log += ((Action<int>)Log).ToString() + ";";
                    return log;
                }
            }
            """,
        ["collections"] = """
            using System;
            using System.Collections.Generic;
            public struct Cell { public int X, Y; public Cell(int x, int y) { X = x; Y = y; } }
            public class Name
            {
                public string Text; public Name(string text) { Text = text; }
                public override bool Equals(object o) => o is Name n && n.Text == Text;
                public override int GetHashCode() => Text.Length;
            }
            public static class Program
            {
                public static string Run()
                {
                    var log = "";
                    var list = new List<int> { 5, 3, 9 };
                    list.Add(1); list.Insert(0, 7); list.Remove(3); list.RemoveAt(list.Count - 1);
                    log += $"{list.Count} {list[0]} {list.IndexOf(9)} {list.Contains(4)};";
                    list.Sort(); foreach (var n in list) log += n + ","; log += ";";
                    list.Sort((a, b) => b.CompareTo(a)); log += string.Join("|", list.ToArray()) + ";";
                    log += list.Find(n => n < 7) + " " + list.FindIndex(n => n == 5) + " " + list.Exists(n => n > 100) + ";";
                    log += list.RemoveAll(n => n % 2 == 1) + " left " + list.Count + ";";
                    var cells = new List<Cell> { new Cell(1, 2) };
                    var cell = cells[0]; cell.X = 50; log += cells[0].X + ";";
                    var names = new List<string> { "b", "c", "a" }; names.Sort(); names.Reverse(); log += string.Join("", names.ToArray()) + ";";
                    var ages = new Dictionary<string, int>();
                    ages["ann"] = 30; ages["bob"] = 25; ages.Add("cy", 41); ages["ann"] = 31;
                    log += ages.Count + " " + ages["ann"] + " " + ages.ContainsKey("bob") + " " + ages.ContainsValue(41) + ";";
                    foreach (var pair in ages) log += pair.Key + "=" + pair.Value + ",";
                    ages.Remove("bob"); ages["dee"] = 9;
                    foreach (var (key, value) in ages) log += key + value;
                    foreach (var key in ages.Keys) log += key[0];
                    foreach (var value in ages.Values) log += value % 10;
                    log += ages.TryGetValue("zed", out var missing) + "" + missing + ages.TryGetValue("cy", out var found) + found + ";";
                    try { var x = ages["zed"]; } catch (KeyNotFoundException e) { log += e.Message + ";"; }
                    try { ages.Add("cy", 1); } catch (ArgumentException e) { log += e.Message + ";"; }
                    var byName = new Dictionary<Name, int> { [new Name("x")] = 1 };
                    byName[new Name("x")] = 2; byName[new Name("yy")] = 3; log += byName.Count + "" + byName[new Name("x")] + ";";
                    var seen = new HashSet<int>(); log += seen.Add(4) + "" + seen.Add(4) + seen.Contains(4) + seen.Remove(4) + seen.Count + ";";
                    var queue = new Queue<string>(); queue.Enqueue("a"); queue.Enqueue("b"); log += queue.Dequeue() + queue.Peek() + queue.Count;
                    foreach (var q in queue) log += q;
                    log += queue.TryDequeue(out var last) + last + queue.TryDequeue(out var none) + (none == null) + ";";
                    try { queue.Dequeue(); } catch (InvalidOperationException e) { log += e.Message + ";"; }
                    var stack = new Stack<int>(); stack.Push(1); stack.Push(2); stack.Push(3); log += stack.Pop() + "" + stack.Peek();
                    foreach (var v in stack) log += v; log += ";";
                    try { foreach (var n in list) list.Add(n); } catch (InvalidOperationException e) { log += e.Message + ";"; }
                    try { var bad = list[99]; } catch (ArgumentOutOfRangeException) { log += "range;"; }
                    double pi = 3.14159; int count = 42; char c = 'z'; bool yes = true; long big = 1234567890123;
                    log += $"[{pi:F2}] [{count,5}] [{count,-5}] [{count:X}] [{c}] [{yes}] [{big:N0}] [{null}] [{cells[0].Y}] [{new Name("n").Text}] [{1.5f}]";
                    return log;
                }
            }
            """,
        ["iterators"] = """
            using System;
            using System.Collections;
            using System.Collections.Generic;
            public class Countdown : IEnumerable<int>
            {
                int from; public Countdown(int from) { this.from = from; }
                public IEnumerator<int> GetEnumerator() { for (int i = from; i > 0; i--) yield return i; }
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            public static class Program
            {
                static string log = "";
                static IEnumerable<int> Evens(int limit) { for (int i = 0; i <= limit; i += 2) yield return i; }
                static IEnumerable<string> Words() { yield return "alpha"; try { yield return "beta"; } finally { log += "(done)"; } yield return "gamma"; }
                static IEnumerator Steps() { log += "a"; yield return null; log += "b"; yield return 2.5; log += "c"; }
                static IEnumerable<T> Twice<T>(IEnumerable<T> source) { foreach (var item in source) { yield return item; yield return item; } }
                public static string Run()
                {
                    foreach (var n in Evens(6)) log += n;
                    log += ";";
                    foreach (var w in Words()) { log += w[0]; if (w == "beta") break; }
                    log += ";";
                    var steps = Steps(); while (steps.MoveNext()) log += "[" + steps.Current + "]";
                    log += ";";
                    foreach (var n in new Countdown(3)) log += n;
                    foreach (var n in Twice(new Countdown(2))) log += n;
                    log += ";";
                    var list = new List<int>(); foreach (var n in Evens(4)) list.Add(n); log += list.Count;
                    return log;
                }
            }
            """,
        ["async"] = """
            using System;
            using System.Threading.Tasks;
            public struct Point { public int X; }
            public class Counter
            {
                public int Count;
                public async Task<int> AddAsync(int n) { await Task.CompletedTask; Count += n; return Count; }
            }
            public static class Program
            {
                static string log = "";
                static async Task<int> Square(int n) { await Task.Delay(0); return n * n; }
                static async Task<string> Describe(int n) { var s = await Square(n); var p = new Point { X = s }; return $"{n}^2={p.X}"; }
                static async Task Fail() { await Task.FromResult(1); throw new InvalidOperationException("broken"); }
                static async Task<int> Sum(int[] values) { int total = 0; foreach (var v in values) total += await Task.FromResult(v); return total; }
                static async void Fire() { log += "fired;"; await Task.CompletedTask; }
                public static string Run()
                {
                    log += Describe(7).Result + ";";
                    var task = Sum(new[] { 1, 2, 3, 4 });
                    log += task.IsCompleted + " " + task.GetAwaiter().GetResult() + ";";
                    try { Fail().GetAwaiter().GetResult(); } catch (InvalidOperationException e) { log += "caught " + e.Message + ";"; }
                    var counter = new Counter();
                    log += counter.AddAsync(2).Result + counter.AddAsync(3).Result + ";";
                    Fire();
                    Func<int, Task<int>> lambda = async x => await Square(x) + 1;
                    log += lambda(3).Result;
                    return log;
                }
            }
            """,
    };
}
