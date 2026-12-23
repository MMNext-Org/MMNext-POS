using System;
using System.Collections.Generic;

namespace MMNextPOS.Application.Services
{
    public interface IUnitConversionService
    {
        decimal Convert(decimal quantity, string fromUnit, string toUnit,
            IReadOnlyDictionary<string, decimal>? customFactors = null);
        decimal PricePerUnit(decimal packPrice, string packUnit, string sellUnit,
            IReadOnlyDictionary<string, decimal>? customFactors = null);
    }

    /// <summary>
    /// Unit conversion (dozen/box/kg/g/L/ml) so stock can be bought in packs
    /// and sold in pieces without hand arithmetic. Factors are "base units per
    /// unit"; shops can override pack sizes (e.g. BOX = 24) via custom factors.
    /// </summary>
    public sealed class UnitConversionService : IUnitConversionService
    {
        private static readonly Dictionary<string, decimal> DefaultFactors =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["PCS"] = 1m, ["PC"] = 1m, ["EA"] = 1m, ["UNIT"] = 1m,
                ["DOZEN"] = 12m, ["DZ"] = 12m,
                ["BOX"] = 12m, ["CASE"] = 24m, ["PACK"] = 6m,
                ["KG"] = 1000m, ["G"] = 1m,
                ["L"] = 1000m, ["LITER"] = 1000m, ["ML"] = 1m,
            };

        private static decimal Factor(string unit, IReadOnlyDictionary<string, decimal>? custom)
        {
            if (string.IsNullOrWhiteSpace(unit)) throw new ArgumentException("Unit is required.", nameof(unit));
            var key = unit.Trim();
            if (custom != null)
                foreach (var kv in custom)
                    if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && kv.Value > 0) return kv.Value;
            if (DefaultFactors.TryGetValue(key, out var f)) return f;
            throw new ArgumentException($"Unknown unit '{unit}'. Configure its pack factor first.", nameof(unit));
        }

        public decimal Convert(decimal quantity, string fromUnit, string toUnit,
            IReadOnlyDictionary<string, decimal>? customFactors = null)
            => quantity * Factor(fromUnit, customFactors) / Factor(toUnit, customFactors);

        public decimal PricePerUnit(decimal packPrice, string packUnit, string sellUnit,
            IReadOnlyDictionary<string, decimal>? customFactors = null)
        {
            var units = Convert(1m, packUnit, sellUnit, customFactors);
            if (units <= 0) throw new ArgumentException("Conversion produced no sellable units.");
            return Math.Round(packPrice / units, 2, MidpointRounding.ToEven);
        }
    }
}
