module Build.ResamplingReference

open System
open System.Globalization
open System.Numerics

// These positive normal sample values are dyadic. Retain them exactly until the roots.
let private scaled (value: float) =
    let bits = BitConverter.DoubleToUInt64Bits value
    let significand = bigint ((bits &&& 0x000f_ffff_ffff_ffffUL) ||| (1UL <<< 52))
    let exponent = int (bits >>> 52) - 1023 - 52
    let integer = significand * NormalQuantile.scale

    if exponent >= 0 then
        integer <<< exponent
    else
        let denominator = 1I <<< -exponent

        if integer % denominator <> 0I then
            failwith "Sample exceeds fixed-point precision"

        integer / denominator

let private root degree (n: bigint) =
    let mutable current = 1I <<< ((int (n.GetBitLength()) + degree - 1) / degree)
    let mutable converge = false

    while not converge do
        let next =
            (bigint (degree - 1) * current + n / BigInteger.Pow(current, degree - 1))
            / bigint degree

        if next >= current then
            converge <- true
        else
            current <- next

    current

let private bandwidths offset spread =
    let scale = NormalQuantile.scale

    let sample =
        Array.init 50 (fun i -> scaled (offset + float i * spread)) |> Array.sort

    let n = bigint sample.Length
    let sum = Array.sum sample

    let variance =
        (n * Array.sumBy (fun x -> x * x) sample - sum * sum) / (n * (n - 1I))

    let quartile k =
        let index = (sample.Length - 1) * k
        let lo = index / 4
        let fraction = bigint (index % 4)
        ((4I - fraction) * sample[lo] + fraction * sample[lo + 1]) / 4I

    let lo = min (root 2 variance) ((quartile 3 - quartile 1) * 100I / 134I)
    let decay = root 5 (BigInteger.Pow(scale, 5) / n)

    let rounded coefficient =
        let digits =
            (lo * decay * coefficient / (scale * 100I)).ToString(CultureInfo.InvariantCulture).PadLeft(81, '0')

        Double.Parse(digits.Insert(digits.Length - 80, "."), CultureInfo.InvariantCulture)

    rounded 90I, rounded 106I

let private literal (x: float) =
    let value = x.ToString("R", CultureInfo.InvariantCulture).ToLowerInvariant()

    if value.Contains('.') || value.Contains('e') then
        value
    else
        value + ".0"

let generate () =
    let rows =
        [ 1., 1e-3; 1e9, 1e-3; 1e9, 1e-6; 1e6, 1e-9 ]
        |> List.map (fun (offset, spread) ->
            let silverman, scott = bandwidths offset spread

            "        "
            + String.concat ", " (List.map literal [ offset; spread; silverman; scott ]))

    String.concat
        "\n"
        ([
            "// ./build.sh reference resampling"
            "// each row: the offset, the spread, then the Silverman and Scott bandwidths of offset + i * spread, i < 50"
            ""
            "let private offsetBandwidthCases: struct (float * float * float * float)[] ="
            "    [|"
         ]
         @ rows
         @ [ "    |]"; "" ])
