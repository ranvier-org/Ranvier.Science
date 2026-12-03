module Build.DecimalReference

open System
open System.Globalization
open System.Numerics

// Isolated fixed-point context. Callers choose the extra digits required for cancellation.
type Precision(digits: int) =
    let scale = BigInteger.Pow(10I, digits)

    let atanInverse k =
        let mutable power, denominator, total = scale / k, 1I, 0I

        while power / denominator <> 0I do
            total <- total + power / denominator
            power <- -power / (k * k)
            denominator <- denominator + 2I

        total

    let pi = lazy (16I * atanInverse 5I - 4I * atanInverse 239I)

    // log(x) = 2 atanh((x-1)/(x+1)) after binary range reduction to [1,2].
    let logReduced x =
        let ratio = (x - scale) * scale / (x + scale)
        let ratioSquared = ratio * ratio / scale
        let mutable power, denominator, total = ratio, 1I, 0I

        while power / denominator <> 0I do
            total <- total + power / denominator
            power <- power * ratioSquared / scale
            denominator <- denominator + 2I

        2I * total

    let logTwo = lazy (logReduced (2I * scale))

    member _.Digits = digits
    member _.One = scale
    member _.Pi = pi.Value
    member _.Mul(a, b) = a * b / scale
    member _.Div(a, b) = a * scale / b

    member _.Ln(a: bigint) =
        if a <= 0I then
            invalidArg "a" "A logarithm requires a positive operand."

        let mutable x = a
        let mutable exponent = 0

        while x >= 2I * scale do
            x <- x / 2I
            exponent <- exponent + 1

        while x < scale do
            x <- x * 2I
            exponent <- exponent - 1

        logReduced x + bigint exponent * logTwo.Value

    member _.Exp(a: bigint) =
        // A power of two restores the range without cancellation or repeated squaring error.
        let exponent = int (a / logTwo.Value)
        let reduced = a - bigint exponent * logTwo.Value
        let mutable term, total, n = scale, scale, 0I

        while term <> 0I do
            n <- n + 1I
            term <- term * reduced / (scale * n)
            total <- total + term

        if exponent < 0 then
            total >>> -exponent
        else
            total <<< exponent

    member _.Sqrt(a: bigint) =
        if a = 0I then
            0I
        else
            let n = a * scale
            let mutable root = 1I <<< int ((n.GetBitLength() + 1L) / 2L)
            let mutable next = (root + n / root) / 2I

            while next < root do
                root <- next
                next <- (root + n / root) / 2I

            root

    member _.FromDouble(value: float) =
        let bits = BitConverter.DoubleToUInt64Bits(abs value)
        let exponentBits = int (bits >>> 52)
        let mantissa = bits &&& 0x000f_ffff_ffff_ffffUL

        let m =
            bigint (
                if exponentBits = 0 then
                    mantissa
                else
                    mantissa ||| (1UL <<< 52)
            )
            * scale

        let e = max 1 exponentBits - 1023 - 52
        let result = if e < 0 then m >>> -e else m <<< e
        if value < 0. then -result else result

    member _.ToDouble(a: bigint) =
        Double.Parse(a.ToString(CultureInfo.InvariantCulture) + "e-" + string digits, CultureInfo.InvariantCulture)

let literal (value: float) =
    let s = value.ToString("R", CultureInfo.InvariantCulture).ToLowerInvariant()
    if s.Contains('.') || s.Contains('e') then s else s + ".0"

let verify (evaluate: int -> float) =
    let result = evaluate 60

    if evaluate 80 <> result then
        failwith "Independent precision checks disagree on the rounded double."

    result
