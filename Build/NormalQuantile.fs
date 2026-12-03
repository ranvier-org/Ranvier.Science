module Build.NormalQuantile

open System
open System.Globalization
open System.Numerics

// Fixed-point arithmetic keeps guard digits beyond the precision used for the bisection.
let scale = BigInteger.Pow(10I, 80)
let private mul a b = a * b / scale
let private div a b = a * scale / b

let private sqrt x =
    let n = x * scale
    let mutable estimate = BigInteger.One <<< int ((n.GetBitLength() + 1L) / 2L)
    let mutable next = (estimate + n / estimate) / 2I

    while next < estimate do
        estimate <- next
        next <- (estimate + n / estimate) / 2I

    estimate

let private atanInverse k =
    let mutable power = scale / k
    let mutable denominator = 1I
    let mutable total = 0I

    while power / denominator <> 0I do
        total <- total + power / denominator
        power <- -power / (k * k)
        denominator <- denominator + 2I

    total

let private exp x =
    let mutable term = scale
    let mutable total = scale
    let mutable i = 1I

    while term <> 0I do
        term <- mul term x / i
        total <- total + term
        i <- i + 1I

    total

let private cdf rootTwoPi x =
    let square = mul x x
    let mutable term = x
    let mutable sum = x
    let mutable n = 1I

    while term <> 0I do
        term <- mul term square / (2I * n + 1I)
        sum <- sum + term
        n <- n + 1I

    scale / 2I + mul (div (exp (-square / 2I)) rootTwoPi) sum

let private exactPositiveDouble x =
    let bits = BitConverter.DoubleToUInt64Bits x
    let significand = bigint ((bits &&& 0x000f_ffff_ffff_ffffUL) ||| (1UL <<< 52))
    let exponent = int (bits >>> 52) - 1023 - 52

    if exponent >= 0 then
        (significand * scale) <<< exponent
    else
        (significand * scale) >>> -exponent

let scaledPi () =
    16I * atanInverse 5I - 4I * atanInverse 239I

let calculate () =
    let pi = scaledPi ()
    let distribution = cdf (sqrt (2I * pi))
    let p = exactPositiveDouble 0.975
    let mutable lo, hi = 0I, 10I * scale

    while hi - lo > 1I do
        let mid = (lo + hi) / 2I
        if distribution mid < p then lo <- mid else hi <- mid

    let digits = lo.ToString(CultureInfo.InvariantCulture).PadLeft(81, '0')

    let x =
        Double.Parse(digits.Insert(digits.Length - 80, "."), CultureInfo.InvariantCulture)

    let midLower =
        (exactPositiveDouble (Math.BitDecrement x) + exactPositiveDouble x) / 2I

    let midUpper =
        (exactPositiveDouble (Math.BitIncrement x) + exactPositiveDouble x) / 2I

    if distribution midLower >= p || distribution midUpper <= p then
        failwith "Computed double does not bracket the target probability."

    x.ToString("R", CultureInfo.InvariantCulture)
