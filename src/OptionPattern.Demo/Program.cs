using System;
using System.Diagnostics;
using System.Threading;

namespace OptionPatternDemo;

// ============================================================================
// 1. CUSTOM OPTION<T> IMPLEMENTATION
// ============================================================================

/// <summary>
/// A lightweight container that explicitly models the potential absence of a value.
/// This shifts the responsibility of handling absence away from domain entities,
/// eliminating primitive null-leakage into downstream functions.
/// </summary>
public readonly struct Option<T>
{
    private readonly T? _value;
    private readonly bool _hasValue;

    private Option(T value)
    {
        _value = value;
        _hasValue = true;
    }

    /// <summary>
    /// Creates an Option holding a non-null value.
    /// Uses pattern matching 'is null' to support unconstrained generic type parameters.
    /// </summary>
    public static Option<T> Some(T value)
    {
        if (value is null)
            throw new ArgumentNullException(nameof(value), "Some cannot be initialized with a null value.");
        
        return new Option<T>(value);
    }

    /// <summary>
    /// Creates an empty Option.
    /// </summary>
    public static Option<T> None() => default;

    public bool HasValue => _hasValue;

    /// <summary>
    /// Safely transforms the inner value using the provided mapping function if it exists.
    /// If the Option is empty, the mapping function is ignored, preventing NullReferenceExceptions.
    /// </summary>
    public Option<TOut> Map<TOut>(Func<T, TOut> mapping)
    {
        if (mapping == null) throw new ArgumentNullException(nameof(mapping));
        if (!_hasValue) return Option<TOut>.None();

        var result = mapping(_value!);
        
        // Prevent wrapping a null result back into a Some container.
        // Works for unconstrained TOut generics using 'is null'.
        return result is null ? Option<TOut>.None() : Option<TOut>.Some(result);
    }

    /// <summary>
    /// Extracts the inner value, or executes the fallback function if empty.
    /// Uses lazy evaluation (Func delegate) to avoid running expensive default logic unless necessary.
    /// </summary>
    public T Reduce(Func<T> orElse)
    {
        if (orElse == null) throw new ArgumentNullException(nameof(orElse));
        return _hasValue ? _value! : orElse();
    }

    /// <summary>
    /// Overload for static/already-calculated default fallback values.
    /// WARNING: This evaluates arguments eagerly at the call-site before checking Option state.
    /// </summary>
    public T Reduce(T defaultValue)
    {
        return _hasValue ? _value! : defaultValue;
    }
}

// ============================================================================
// 2. DOMAIN MODELS
// ============================================================================

public class LoyaltyDiscount
{
    public string Code { get; }
    public decimal Percentage { get; }

    public LoyaltyDiscount(string code, decimal percentage)
    {
        Code = code;
        Percentage = percentage;
    }
}

public class Customer
{
    public string Name { get; }
    
    // In traditional code, this is nullable and requires constant defensive if-checks.
    public LoyaltyDiscount? RawDiscount { get; }

    public Customer(string name, LoyaltyDiscount? discount)
    {
        Name = name;
        RawDiscount = discount;
    }

    // Wrap nullable fields with Option<T> directly.
    public Option<LoyaltyDiscount> Discount => 
        RawDiscount != null ? Option<LoyaltyDiscount>.Some(RawDiscount) : Option<LoyaltyDiscount>.None();
}

// ============================================================================
// 3. SERVICE ORCHESTRATION DEMONSTRATING THE DIFFERENCE
// ============================================================================

public class PricingService
{
    /// <summary>
    /// Traditional approach: Cluttered with defensive check boilerplate.
    /// </summary>
    public decimal CalculateFinalPriceTraditional(Customer customer, decimal basePrice)
    {
        if (customer == null)
        {
            return basePrice;
        }

        decimal discountPercentage;
        if (customer.RawDiscount != null)
        {
            discountPercentage = customer.RawDiscount.Percentage;
        }
        else
        {
            discountPercentage = GetExpensiveDatabaseFallbackDiscount();
        }

        var discountAmount = basePrice * (discountPercentage / 100m);
        return basePrice - discountAmount;
    }

    /// <summary>
    /// Eager Option approach: Evaluates the fallback argument immediately.
    /// Demonstrates the performance trap where default-generating methods execute regardless of Option presence.
    /// </summary>
    public decimal CalculateFinalPriceEagerOption(Customer customer, decimal basePrice)
    {
        if (customer == null) return basePrice;

        // The Trap: GetExpensiveDatabaseFallbackDiscount() is called eagerly to satisfy the argument parameter!
        var discountPercentage = customer.Discount
            .Map(d => d.Percentage)
            .Reduce(GetExpensiveDatabaseFallbackDiscount());

        var discountAmount = basePrice * (discountPercentage / 100m);
        return basePrice - discountAmount;
    }

    /// <summary>
    /// Lazy Option approach: Evaluates fallback lazily using a delegate.
    /// Fixes the performance trap, bypassing the database call when the Option contains a value.
    /// </summary>
    public decimal CalculateFinalPriceLazyOption(Customer customer, decimal basePrice)
    {
        if (customer == null) return basePrice;

        // The Fix: GetExpensiveDatabaseFallbackDiscount is wrapped in a delegate and called lazily only when empty!
        var discountPercentage = customer.Discount
            .Map(d => d.Percentage)
            .Reduce(() => GetExpensiveDatabaseFallbackDiscount());

        var discountAmount = basePrice * (discountPercentage / 100m);
        return basePrice - discountAmount;
    }

    private decimal GetExpensiveDatabaseFallbackDiscount()
    {
        Console.WriteLine("  [FALLBACK-LOG] Fetching default discount from database...");
        Thread.Sleep(500); // Simulate expensive IO latency / DB query
        return 5.0m;       // 5% store fallback discount
    }
}

// ============================================================================
// 4. PROGRAM RUNNER
// ============================================================================

public class Program
{
    public static void Main(string[] args)
    {
        var pricingService = new PricingService();
        var basePrice = 100.00m;

        var goldDiscount = new LoyaltyDiscount("GOLD_MEMBERSHIP", 20.0m);
        var goldCustomer = new Customer("Alice", goldDiscount);
        var standardCustomer = new Customer("Bob", null);

        Console.WriteLine("=================================================================");
        Console.WriteLine("DEMO: EAGER VS LAZY REDUCE EVALUATION IN OPTION PATTERN");
        Console.WriteLine("=================================================================\n");

        // ---------------------------------------------------------------------
        // Scenario 1: Customer HAS a discount (Alice - Gold Membership)
        // ---------------------------------------------------------------------
        Console.WriteLine("--- SCENARIO 1: Alice has a 20% discount (Gold Membership) ---");
        Console.WriteLine("We expect to calculate price without executing the database fallback.");

        Console.WriteLine("\n[Running Eager Option (Reduce(T defaultValue))]:");
        var sw = Stopwatch.StartNew();
        var p1 = pricingService.CalculateFinalPriceEagerOption(goldCustomer, basePrice);
        sw.Stop();
        Console.WriteLine($"Result: Alice price = ${p1.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} | Time taken: {sw.ElapsedMilliseconds}ms");
        Console.WriteLine("(Notice: The database fallback was logged and executed anyway, causing latency!)");

        Console.WriteLine("\n[Running Lazy Option (Reduce(Func<T> orElse))]:");
        sw.Restart();
        var p2 = pricingService.CalculateFinalPriceLazyOption(goldCustomer, basePrice);
        sw.Stop();
        Console.WriteLine($"Result: Alice price = ${p2.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} | Time taken: {sw.ElapsedMilliseconds}ms");
        Console.WriteLine("(Notice: Bypassed database call entirely. Running in near 0ms!)");

        // ---------------------------------------------------------------------
        // Scenario 2: Customer DOES NOT have a discount (Bob - Standard Customer)
        // ---------------------------------------------------------------------
        Console.WriteLine("\n-----------------------------------------------------------------");
        Console.WriteLine("--- SCENARIO 2: Bob has no discount (Standard Customer) ---");
        Console.WriteLine("Both options should evaluate the database fallback as Bob is empty.");

        Console.WriteLine("\n[Running Eager Option]:");
        sw.Restart();
        var p3 = pricingService.CalculateFinalPriceEagerOption(standardCustomer, basePrice);
        sw.Stop();
        Console.WriteLine($"Result: Bob price = ${p3.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} | Time taken: {sw.ElapsedMilliseconds}ms");

        Console.WriteLine("\n[Running Lazy Option]:");
        sw.Restart();
        var p4 = pricingService.CalculateFinalPriceLazyOption(standardCustomer, basePrice);
        sw.Stop();
        Console.WriteLine($"Result: Bob price = ${p4.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} | Time taken: {sw.ElapsedMilliseconds}ms");

        Console.WriteLine("\n=================================================================");
    }
}
