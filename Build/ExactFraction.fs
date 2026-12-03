module Build.ExactFraction

open System
open System.Numerics

type Fraction = private { N: bigint; D: bigint }

let create n d =
    if d = 0I then
        raise (DivideByZeroException())

    let g = BigInteger.GreatestCommonDivisor(n, d) * bigint d.Sign
    { N = n / g; D = d / g }

let numerator x = x.N
let denominator x = x.D
let ofInt (n: int) = create (bigint n) 1I
let zero = ofInt 0
let one = ofInt 1

let add x y =
    create (x.N * y.D + y.N * x.D) (x.D * y.D)

let sub x y =
    create (x.N * y.D - y.N * x.D) (x.D * y.D)

let mul x y = create (x.N * y.N) (x.D * y.D)
let div x y = create (x.N * y.D) (x.D * y.N)

let compare x y =
    Operators.compare (x.N * y.D) (y.N * x.D)

let ofDouble (x: float) =
    if not (Double.IsFinite x) then
        invalidArg "x" "Expected a finite double."

    let bits = BitConverter.DoubleToUInt64Bits(abs x)
    let exponent = int (bits >>> 52)
    let mantissa = bits &&& 0xfffffffffffffUL

    let n =
        bigint (if exponent = 0 then mantissa else mantissa ||| (1UL <<< 52))
        * bigint (sign x)

    let shift = max 1 exponent - 1075
    create (n <<< max 0 shift) (1I <<< max 0 -shift)

let toDouble x =
    if x.N.IsZero then
        0.0
    else
        let n = abs x.N
        let e = int (n.GetBitLength() - x.D.GetBitLength())
        let below = (n <<< max 0 -e) < (x.D <<< max 0 e)
        let shift = max -1074 (e - (if below then 1 else 0) - 52)
        let d = x.D <<< max 0 shift
        let q, r = BigInteger.DivRem(n <<< max 0 -shift, d)

        let rounded =
            if 2I * r > d || (2I * r = d && not q.IsEven) then
                q + 1I
            else
                q

        Math.ScaleB(float rounded * float x.N.Sign, shift)
