module Build.NumericsReference

open System
open System.Globalization

let private dyadic (x: float) =
    let bits = BitConverter.DoubleToUInt64Bits x
    let significand = bigint ((bits &&& 0x000f_ffff_ffff_ffffUL) ||| (1UL <<< 52))
    significand, int (bits >>> 52) - 1023 - 52

let private midpoint a b =
    let x, ex = dyadic a
    let y, ey = dyadic b
    let e = min ex ey
    (x <<< (ex - e)) + (y <<< (ey - e)), e - 1

let private compareScaled (a: bigint) ea (b: bigint) eb =
    let e = min ea eb
    compare (a <<< (ea - e)) (b <<< (eb - e))

let private round root (n: bigint) d e =
    let approximation = Math.ScaleB(float n / float d, e)
    let mutable candidate = if root then sqrt approximation else approximation

    let compareMid (m, em) =
        if root then
            compareScaled n e (d * m * m) (2 * em)
        else
            compareScaled n e (d * m) em

    let mutable doneRounding = false

    while not doneRounding do
        let previous, next = Math.BitDecrement candidate, Math.BitIncrement candidate
        let odd = BitConverter.DoubleToUInt64Bits candidate &&& 1UL <> 0UL
        let lower = compareMid (midpoint previous candidate)
        let upper = compareMid (midpoint candidate next)

        if lower < 0 || (lower = 0 && odd) then
            candidate <- previous
        elif upper > 0 || (upper = 0 && odd) then
            candidate <- next
        else
            doneRounding <- true

    candidate.ToString("R", CultureInfo.InvariantCulture)

let private exactSamples values =
    let parts = Array.map dyadic values
    let exponent = parts |> Array.map snd |> Array.min
    Array.map (fun (m, e) -> m <<< (e - exponent)) parts, exponent

let generate () =
    let mutable seed = 20261121.

    let contributions =
        Array.init 1000 (fun _ ->
            seed <- seed * 16807. % 2147483647.
            seed / 2147483647. * 10.)

    let c, ce = exactSamples contributions

    let sumSquares values =
        Array.sumBy (fun (x: bigint) -> x * x) values

    let root = round true (sumSquares c) 1I (2 * ce)

    let moments =
        Array.init 1000 (fun i -> 1e6 + ((float ((i * 7919) % 1000)) / 500. - 1.))

    let m, me = exactSamples moments
    let count = bigint m.Length
    let sum = Array.sum m

    let variance =
        round false (count * sumSquares m - sum * sum) (count * (count - 1I)) (2 * me)

    String.concat
        "\n"
        [
            "// ./build.sh reference numerics"
            "// the root of the sum of the squared contributions of UncertainTests.fs, and the sample variance of the"
            "// offset sample of MomentsTests.fs, each exact from the doubles"
            ""
            "let private rootSumOfSquares = " + root
            "let private offsetSampleVariance = " + variance
        ]
