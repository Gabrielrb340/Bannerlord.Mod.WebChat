using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Statecraft.Projects
{
    /// <summary>
    /// Mini-language for AiRule.Condition. Deliberately small (no parentheses), easy to write in XML:
    /// <code>
    ///   expression := and_clause ( "or" and_clause )*
    ///   and_clause := comparison ( "and" comparison )*
    ///   comparison := metric operator value          operators: &lt; &lt;= &gt; &gt;= == !=
    /// </code>
    /// Examples: "security &lt; 30", "season == winter or food &lt; 20", "hearth &gt; 400 and clan_gold &gt; 50000".
    /// In XML, &lt; must be written as &amp;lt;.
    /// Parsed ONCE when the project is loaded (invalid syntax = validation error); evaluated by the lords' AI (step 4).
    /// </summary>
    public sealed class AiCondition
    {
        /// <summary>Metrics the evaluator (step 4) supplies. "season" is compared by name.</summary>
        public static readonly IReadOnlyDictionary<string, string> KnownMetrics = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["hearth"] = "village Hearth",
            ["security"] = "effective security (0-100)",
            ["loyalty"] = "bound town loyalty (0-100)",
            ["prosperity"] = "bound town prosperity",
            ["food"] = "bound town food stocks",
            ["health"] = "village health (0-100)",
            ["welfare"] = "village welfare / quality of life (0-100)",
            ["bandits_nearby"] = "nearby bandit parties",
            ["clan_gold"] = "gold of the evaluated clan's leader",
            ["clan_influence"] = "influence of the evaluated clan",
            ["active_projects"] = "active projects in the village",
            ["season"] = "spring | summer | autumn | winter",
        };

        private static readonly Regex ComparisonRegex =
            new Regex(@"^\s*([a-z_]+)\s*(<=|>=|==|!=|<|>)\s*([A-Za-z_]+|-?\d+(?:\.\d+)?)\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex OrSplit = new Regex(@"\s+or\s+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AndSplit = new Regex(@"\s+and\s+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly List<List<Comparison>> _orOfAnds;

        private AiCondition(string source, List<List<Comparison>> orOfAnds)
        {
            Source = source;
            _orOfAnds = orOfAnds;
        }

        public static AiCondition Always { get; } = new AiCondition(string.Empty, new List<List<Comparison>>());

        public string Source { get; }
        public bool IsAlways => _orOfAnds.Count == 0;

        public static bool TryParse(string text, out AiCondition condition, out string error)
        {
            condition = Always;
            error = null;
            if (string.IsNullOrWhiteSpace(text)) return true;

            var orOfAnds = new List<List<Comparison>>();
            foreach (var orPart in OrSplit.Split(text.Trim()))
            {
                var ands = new List<Comparison>();
                foreach (var andPart in AndSplit.Split(orPart))
                {
                    var m = ComparisonRegex.Match(andPart);
                    if (!m.Success)
                    {
                        error = $"invalid comparison: '{andPart.Trim()}'";
                        return false;
                    }
                    var metric = m.Groups[1].Value.ToLowerInvariant();
                    if (!KnownMetrics.ContainsKey(metric))
                    {
                        error = $"unknown metric '{metric}' (valid: {string.Join(", ", KnownMetrics.Keys)})";
                        return false;
                    }
                    var op = m.Groups[2].Value;
                    var rawValue = m.Groups[3].Value;
                    var isNumber = double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var number);
                    if (metric == "season")
                    {
                        if (isNumber || !IsSeason(rawValue) || (op != "==" && op != "!="))
                        {
                            error = $"'season' only accepts == or != with spring/summer/autumn/winter: '{andPart.Trim()}'";
                            return false;
                        }
                    }
                    else if (!isNumber)
                    {
                        error = $"'{metric}' requires a number: '{andPart.Trim()}'";
                        return false;
                    }
                    ands.Add(new Comparison(metric, op, number, rawValue.ToLowerInvariant()));
                }
                orOfAnds.Add(ands);
            }
            condition = new AiCondition(text.Trim(), orOfAnds);
            return true;
        }

        /// <summary>
        /// Evaluates the condition. <paramref name="numericMetric"/> returns the metric value (except "season");
        /// <paramref name="season"/> is the current season name in lowercase.
        /// </summary>
        public bool Evaluate(Func<string, float> numericMetric, string season) =>
            IsAlways || _orOfAnds.Any(ands => ands.All(c => c.Evaluate(numericMetric, season)));

        public override string ToString() => IsAlways ? "(always)" : Source;

        private static bool IsSeason(string s) =>
            s.Equals("spring", StringComparison.OrdinalIgnoreCase) || s.Equals("summer", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("autumn", StringComparison.OrdinalIgnoreCase) || s.Equals("winter", StringComparison.OrdinalIgnoreCase);

        private sealed class Comparison
        {
            private readonly string _metric;
            private readonly string _op;
            private readonly double _number;
            private readonly string _text;

            public Comparison(string metric, string op, double number, string text)
            {
                _metric = metric;
                _op = op;
                _number = number;
                _text = text;
            }

            public bool Evaluate(Func<string, float> numericMetric, string season)
            {
                if (_metric == "season")
                {
                    var equal = string.Equals(season, _text, StringComparison.OrdinalIgnoreCase);
                    return _op == "==" ? equal : !equal;
                }
                double v = numericMetric(_metric);
                switch (_op)
                {
                    case "<": return v < _number;
                    case "<=": return v <= _number;
                    case ">": return v > _number;
                    case ">=": return v >= _number;
                    case "==": return Math.Abs(v - _number) < 1e-6;
                    case "!=": return Math.Abs(v - _number) >= 1e-6;
                    default: return false;
                }
            }
        }
    }
}
