using System.Globalization;
using System.Numerics;

namespace Tralys.Ui.Rendering;

/// <summary>SVG path data, parsed once into absolute lines and cubic curves (arcs and quadratics converted), with the
/// tight bounds a uniform stretch fits.</summary>
public sealed class SvgPath
{
    enum Verb : byte
    {
        Move,
        Line,
        Cubic,
        Close,
    }

    readonly Verb[] _verbs;
    readonly Vector2[] _points;

    SvgPath(Verb[] verbs, Vector2[] points, Rect bounds)
    {
        _verbs = verbs;
        _points = points;
        Bounds = bounds;
    }

    public Rect Bounds { get; }

    /// <summary>Adds the figures to <paramref name="path"/>, each point mapped through <paramref name="transform"/>.</summary>
    [FramePath]
    public void AddTo(PathBuilder path, Matrix3x2 transform)
    {
        var p = 0;
        for (var i = 0; i < _verbs.Length; i++)
        {
            switch (_verbs[i])
            {
                case Verb.Move:
                    path.MoveTo(Vector2.Transform(_points[p++], transform));
                    break;
                case Verb.Line:
                    path.LineTo(Vector2.Transform(_points[p++], transform));
                    break;
                case Verb.Cubic:
                    path.CubicTo(
                        Vector2.Transform(_points[p], transform),
                        Vector2.Transform(_points[p + 1], transform),
                        Vector2.Transform(_points[p + 2], transform)
                    );
                    p += 3;
                    break;
                default:
                    path.Close();
                    break;
            }
        }
    }

    /// <summary>The transform that fits <see cref="Bounds"/> uniformly into <paramref name="box"/>, centred, as a
    /// stretched path would.</summary>
    [FramePath]
    public Matrix3x2 Fit(Size box)
    {
        var b = Bounds;
        if (b.Width <= 0f && b.Height <= 0f)
            return Matrix3x2.Identity;
        var scale = MathF.Min(
            b.Width > 0f ? box.Width / b.Width : float.MaxValue,
            b.Height > 0f ? box.Height / b.Height : float.MaxValue
        );
        var offset = new Vector2(
            (box.Width - b.Width * scale) / 2f - b.X * scale,
            (box.Height - b.Height * scale) / 2f - b.Y * scale
        );
        return Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(offset);
    }

    public static SvgPath Parse(string data) => new Reader(data).Read();

    ref struct Reader(string data)
    {
        readonly List<Verb> _verbs = [];
        readonly List<Vector2> _points = [];
        int _at;
        Vector2 _current;
        Vector2 _start;
        Vector2 _lastControl;
        char _last;

        public SvgPath Read()
        {
            var command = '\0';
            while (true)
            {
                SkipSeparators();
                if (_at >= data.Length)
                    break;
                var c = data[_at];
                if (char.IsLetter(c) && c is not ('e' or 'E'))
                {
                    command = c;
                    _at++;
                }
                else if (command == '\0')
                    throw new FormatException($"Path data starts with '{c}', not a command.");
                Apply(command);
                if (command is 'M')
                    command = 'L';
                else if (command is 'm')
                    command = 'l';
                else if (command is 'Z' or 'z')
                    command = '\0';
            }
            return new SvgPath([.. _verbs], [.. _points], TightBounds());
        }

        void Apply(char command)
        {
            var relative = char.IsLower(command);
            var origin = relative ? _current : Vector2.Zero;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    _current = _start = origin + Point();
                    Add(Verb.Move, _current);
                    break;
                case 'L':
                    LineTo(origin + Point());
                    break;
                case 'H':
                    LineTo(new Vector2(Number() + (relative ? _current.X : 0f), _current.Y));
                    break;
                case 'V':
                    LineTo(new Vector2(_current.X, Number() + (relative ? _current.Y : 0f)));
                    break;
                case 'C':
                {
                    var c1 = origin + Point();
                    var c2 = origin + Point();
                    CubicTo(c1, c2, origin + Point());
                    break;
                }
                case 'S':
                {
                    var c1 = _last is 'C' or 'S' ? 2f * _current - _lastControl : _current;
                    var c2 = origin + Point();
                    CubicTo(c1, c2, origin + Point());
                    break;
                }
                case 'Q':
                {
                    var control = origin + Point();
                    QuadTo(control, origin + Point());
                    break;
                }
                case 'T':
                {
                    var control = _last is 'Q' or 'T' ? 2f * _current - _lastControl : _current;
                    QuadTo(control, origin + Point());
                    break;
                }
                case 'A':
                {
                    var radius = new Vector2(MathF.Abs(Number()), MathF.Abs(Number()));
                    var rotation = Number();
                    var large = Flag();
                    var sweep = Flag();
                    ArcTo(radius, rotation, large, sweep, origin + Point());
                    break;
                }
                case 'Z':
                    _verbs.Add(Verb.Close);
                    _current = _start;
                    break;
                default:
                    throw new FormatException($"Path command '{command}' is not SVG's.");
            }
            _last = char.ToUpperInvariant(command);
        }

        readonly void Add(Verb verb, Vector2 point)
        {
            _verbs.Add(verb);
            _points.Add(point);
        }

        void LineTo(Vector2 end)
        {
            Add(Verb.Line, end);
            _current = end;
        }

        void CubicTo(Vector2 c1, Vector2 c2, Vector2 end)
        {
            _verbs.Add(Verb.Cubic);
            _points.Add(c1);
            _points.Add(c2);
            _points.Add(end);
            _lastControl = c2;
            _current = end;
        }

        void QuadTo(Vector2 control, Vector2 end)
        {
            CubicTo(
                _current + 2f / 3f * (control - _current),
                end + 2f / 3f * (control - end),
                end
            );
            _lastControl = control;
        }

        void ArcTo(Vector2 radius, float rotationDegrees, bool large, bool sweep, Vector2 end)
        {
            var from = _current;
            if (from == end)
                return;
            if (radius.X == 0f || radius.Y == 0f)
            {
                LineTo(end);
                return;
            }
            var phi = rotationDegrees * MathF.PI / 180f;
            var (sin, cos) = MathF.SinCos(phi);
            var half = (from - end) / 2f;
            var p = new Vector2(cos * half.X + sin * half.Y, -sin * half.X + cos * half.Y);
            var lambda = p.X * p.X / (radius.X * radius.X) + p.Y * p.Y / (radius.Y * radius.Y);
            if (lambda > 1f)
                radius *= MathF.Sqrt(lambda);
            var rx2 = radius.X * radius.X;
            var ry2 = radius.Y * radius.Y;
            var numerator = rx2 * ry2 - rx2 * p.Y * p.Y - ry2 * p.X * p.X;
            var denominator = rx2 * p.Y * p.Y + ry2 * p.X * p.X;
            var root = MathF.Sqrt(MathF.Max(0f, numerator / denominator));
            if (large == sweep)
                root = -root;
            var cp = new Vector2(
                root * radius.X * p.Y / radius.Y,
                -root * radius.Y * p.X / radius.X
            );
            var center = new Vector2(
                cos * cp.X - sin * cp.Y + (from.X + end.X) / 2f,
                sin * cp.X + cos * cp.Y + (from.Y + end.Y) / 2f
            );
            var start = Angle(new Vector2(1f, 0f), (p - cp) / radius);
            var delta = Angle((p - cp) / radius, (-p - cp) / radius);
            if (!sweep && delta > 0f)
                delta -= 2f * MathF.PI;
            else if (sweep && delta < 0f)
                delta += 2f * MathF.PI;
            // A chord so short its square underflows has no centre to sweep about.
            if (float.IsNaN(delta))
            {
                LineTo(end);
                return;
            }
            var pieces = Math.Max(
                1,
                (int)MathF.Ceiling(MathF.Abs(delta) / (MathF.PI / 2f) - 0.001f)
            );
            var step = delta / pieces;
            var k = 4f / 3f * MathF.Tan(step / 4f);
            for (var i = 0; i < pieces; i++)
            {
                var a1 = start + i * step;
                var a2 = a1 + step;
                var (s1, c1) = MathF.SinCos(a1);
                var (s2, c2) = MathF.SinCos(a2);
                var e1 = new Vector2(c1 - k * s1, s1 + k * c1);
                var e2 = new Vector2(c2 + k * s2, s2 - k * c2);
                var e3 = new Vector2(c2, s2);
                CubicTo(
                    OnEllipse(e1, radius, sin, cos, center),
                    OnEllipse(e2, radius, sin, cos, center),
                    i == pieces - 1 ? end : OnEllipse(e3, radius, sin, cos, center)
                );
            }
        }

        static Vector2 OnEllipse(Vector2 unit, Vector2 radius, float sin, float cos, Vector2 center)
        {
            var x = unit.X * radius.X;
            var y = unit.Y * radius.Y;
            return new Vector2(cos * x - sin * y, sin * x + cos * y) + center;
        }

        static float Angle(Vector2 u, Vector2 v) =>
            MathF.Atan2(u.X * v.Y - u.Y * v.X, Vector2.Dot(u, v));

        Vector2 Point()
        {
            var x = Number();
            return new Vector2(x, Number());
        }

        bool Flag()
        {
            SkipSeparators();
            if (_at < data.Length && data[_at] is '0' or '1')
                return data[_at++] == '1';
            throw new FormatException($"Expected an arc flag at {_at}.");
        }

        float Number()
        {
            SkipSeparators();
            var begin = _at;
            if (_at < data.Length && data[_at] is '+' or '-')
                _at++;
            var dot = false;
            while (_at < data.Length)
            {
                var c = data[_at];
                if (char.IsAsciiDigit(c))
                    _at++;
                else if (c == '.' && !dot)
                {
                    dot = true;
                    _at++;
                }
                else if (c is 'e' or 'E')
                {
                    dot = true;
                    _at++;
                    if (_at < data.Length && data[_at] is '+' or '-')
                        _at++;
                }
                else
                    break;
            }
            if (_at == begin)
                throw new FormatException($"Expected a number at {begin}.");
            return float.Parse(
                data.AsSpan(begin, _at - begin),
                NumberStyles.Float,
                CultureInfo.InvariantCulture
            );
        }

        void SkipSeparators()
        {
            while (_at < data.Length && (data[_at] == ',' || char.IsWhiteSpace(data[_at])))
                _at++;
        }

        readonly Rect TightBounds()
        {
            if (_points.Count == 0)
                return default;
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            var p = 0;
            var current = Vector2.Zero;
            var start = Vector2.Zero;
            foreach (var verb in _verbs)
            {
                switch (verb)
                {
                    case Verb.Move:
                        current = start = _points[p++];
                        Include(ref min, ref max, current);
                        break;
                    case Verb.Line:
                        current = _points[p++];
                        Include(ref min, ref max, current);
                        break;
                    case Verb.Cubic:
                        IncludeCubic(
                            ref min,
                            ref max,
                            current,
                            _points[p],
                            _points[p + 1],
                            _points[p + 2]
                        );
                        current = _points[p + 2];
                        p += 3;
                        break;
                    case Verb.Close:
                        current = start;
                        break;
                }
            }
            return new Rect(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }

        static void Include(ref Vector2 min, ref Vector2 max, Vector2 point)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        static void IncludeCubic(
            ref Vector2 min,
            ref Vector2 max,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3
        )
        {
            Include(ref min, ref max, p3);
            Span<float> roots = stackalloc float[4];
            var count = Extremes(p0.X, p1.X, p2.X, p3.X, roots);
            count += Extremes(p0.Y, p1.Y, p2.Y, p3.Y, roots[count..]);
            for (var i = 0; i < count; i++)
            {
                var t = roots[i];
                var u = 1f - t;
                Include(
                    ref min,
                    ref max,
                    u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3
                );
            }
        }

        static int Extremes(float a, float b, float c, float d, Span<float> roots)
        {
            var qa = -a + 3f * b - 3f * c + d;
            var qb = 2f * (a - 2f * b + c);
            var qc = b - a;
            var count = 0;
            if (MathF.Abs(qa) < 1e-6f)
            {
                if (MathF.Abs(qb) > 1e-6f)
                    count = Keep(-qc / qb, roots, count);
                return count;
            }
            var discriminant = qb * qb - 4f * qa * qc;
            if (discriminant < 0f)
                return 0;
            var root = MathF.Sqrt(discriminant);
            count = Keep((-qb + root) / (2f * qa), roots, count);
            return Keep((-qb - root) / (2f * qa), roots, count);
        }

        static int Keep(float t, Span<float> roots, int count)
        {
            if (t > 0f && t < 1f)
                roots[count++] = t;
            return count;
        }
    }
}
