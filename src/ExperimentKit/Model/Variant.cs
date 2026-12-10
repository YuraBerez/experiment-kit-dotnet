namespace ExperimentKit;

/// <summary>One option of an experiment.</summary>
/// <param name="Key">The variant key. It matches <c>^[a-z0-9][a-z0-9._-]{0,63}$</c> and is unique in the experiment.</param>
/// <param name="WeightBasisPoints">The share of the traffic, from 0 to 10000 basis points. A variant with weight 0 gets no subject.</param>
/// <param name="Payload">An optional JSON value of 8192 UTF-8 bytes or fewer. The library gives it to the client and does not read it.</param>
public sealed record Variant(string Key, int WeightBasisPoints, string? Payload = null);
