module Build.GammaReference

open System
open System.Numerics
open Build.DecimalReference

let private numbers = lazy (ZetaReference.bernoulli 62)

let private coefficient psi k =
    let n, d = numbers.Value[2 * k]
    let factor = if psi then 2 * k else 2 * k * (2 * k - 1)
    let denominator = bigint factor * d
    let gcd = BigInteger.GreatestCommonDivisor(n, denominator)
    n / gcd, denominator / gcd

let private factorial n =
    seq { 2..n } |> Seq.fold (fun acc i -> acc * bigint i) 1I

let private trig (c: Precision) cosine z =
    let one = c.One
    let r = z % (2I * one)

    let reduced =
        if r > one then r - 2I * one
        elif r < -one then r + 2I * one
        else r

    let t = c.Mul(c.Pi, reduced)
    let square = c.Mul(t, t)
    let mutable term = if cosine then one else t
    let mutable result = term
    let mutable n = if cosine then 0I else 1I

    while term <> 0I do
        term <- -c.Mul(term, square) / ((n + 1I) * (n + 2I))
        result <- result + term
        n <- n + 2I

    result

let private asymptotic (c: Precision) psi w =
    let inv = c.Div(c.One, w)
    let square = c.Mul(inv, inv)
    let mutable power = if psi then square else inv
    let mutable sum = 0I

    for k in 1..31 do
        let n, d = coefficient psi k
        let term = n * power / d

        if k = 31 then
            if abs term * BigInteger.Pow(10I, 60) >= c.One then
                failwith "First omitted term exceeds the Stirling error bound."
        else
            sum <- sum + term

        power <- c.Mul(power, square)

    sum

let private shifted (c: Precision) z =
    let n = int (max 0I ((40I * c.One - z + c.One - 1I) / c.One))
    n, z + bigint n * c.One

let rec lnGamma (c: Precision) z =
    if z < 0I then
        c.Ln(c.Pi) - c.Ln(abs (trig c false z)) - lnGamma c (c.One - z)
    elif z = 0I then
        invalidArg "z" "Gamma has a pole at zero."
    elif z < 40I * c.One && z % c.One = 0I then
        c.Ln(factorial (int (z / c.One) - 1) * c.One)
    else
        let n, w = shifted c z
        let mutable product = c.One

        for k in 0 .. n - 1 do
            product <- c.Mul(product, z + bigint k * c.One)

        c.Mul(w - c.One / 2I, c.Ln w) - w + c.Ln(2I * c.Pi) / 2I + asymptotic c false w
        - c.Ln(product)

let gammaValue (c: Precision) z =
    if z > 0I then
        c.Exp(lnGamma c z)
    else
        c.Div(c.Pi, c.Mul(trig c false z, c.Exp(lnGamma c (c.One - z))))

let rec digamma (c: Precision) z =
    if z < 0I then
        digamma c (c.One - z) - c.Div(c.Mul(c.Pi, trig c true z), trig c false z)
    else
        let n, w = shifted c z
        let mutable shift = 0I

        for k in 0 .. n - 1 do
            shift <- shift + c.Div(c.One, z + bigint k * c.One)

        c.Ln(w) - c.Div(c.One, 2I * w) - asymptotic c true w - shift

let betaLn c a b =
    lnGamma c a + lnGamma c b - lnGamma c (a + b)

let betaValue (c: Precision) a b = c.Exp(betaLn c a b)

let logFactorial (c: Precision) n =
    if n <= 100000 then
        c.Ln(c.One * factorial n)
    else
        lnGamma c ((bigint n + 1I) * c.One)

let logChoose (c: Precision) n k =
    let k = min k (n - k)
    let mutable choose = 1I

    for j in 1..k do
        choose <- choose * bigint (n - k + j) / bigint j

    c.Ln(choose * c.One)

let generate () =
    let bernoulli = numbers.Value

    if
        bernoulli[2] <> (1I, 6I)
        || bernoulli[4] <> (-1I, 30I)
        || bernoulli[12] <> (-691I, 2730I)
        || bernoulli[60] <> (-1215233140483755572040304994079820246041491I, 56786730I)
    then
        failwith "Bernoulli recurrence failed its exact checks."
    // Fixed-point precision also covers binary64 inputs and outputs in the subnormal range.
    let lo, hi = Precision(410), Precision(430)

    let value evaluate =
        let first = lo.ToDouble(evaluate lo)

        if first <> hi.ToDouble(evaluate hi) then
            failwith "Gamma oracle precision checks disagree."

        literal first

    let lines = ResizeArray<string>()
    let add (s: string) = lines.Add s

    let cases (name: string) (typ: string) (rows: string list list) =
        add ("let private " + name + ": " + typ + "[] =")
        add "    [|"

        for row in rows do
            add ("        " + String.concat ", " row)

        add "    |]"
        add ""

    let unary name xs f =
        cases name "(float * float)" [ for x in xs -> [ literal x; value (fun c -> f c (c.FromDouble x)) ] ]

    let betaCases name xs =
        cases
            name
            "(float * float * float * float)"
            [
                for a, b in xs ->
                    [
                        literal a
                        literal b
                        value (fun c -> betaValue c (c.FromDouble a) (c.FromDouble b))
                        value (fun c -> betaLn c (c.FromDouble a) (c.FromDouble b))
                    ]
            ]

    add "// ./build.sh reference gamma"
    add ""
    add "// sqrt(2 pi), ln(2 pi) / 2 and ln pi:"

    for name, f in
        [
            "sqrt_two_pi", (fun (c: Precision) -> c.Sqrt(2I * c.Pi))
            "half_ln_two_pi", (fun c -> c.Ln(2I * c.Pi) / 2I)
            "ln_pi", (fun c -> c.Ln(c.Pi))
        ] do
        add ("//   " + name + " = " + value f)

    for psi, header in
        [
            false, "// B(2k) / (2k (2k - 1)), k = 1..12, the coefficients of Stirling's series for ln Gamma:"
            true, "// B(2k) / (2k), k = 1..12, the coefficients of the asymptotic series for psi:"
        ] do
        add ""
        add header

        for k in 1..12 do
            let n, d = coefficient psi k

            add (
                "//   k = "
                + string k
                + ": "
                + string n
                + (if d = 1I then "" else "/" + string d)
            )

    add ""

    unary
        "gammaLnCases"
        [
            1e-300
            1e-08
            0.001
            0.1
            0.5
            0.9
            1.0
            1.1
            1.5
            1.9
            2.0
            2.5
            3.7
            7.9
            8.0
            10.1
            33.3
            100.5
            171.5
            1000.25
            100000.5
            10000000000.0
            1e+300
            -0.5
            -1.5
            -2.75
            -10.3
            -100.7
            -170.4
            -1000.5
            -10.999999976954987
            -11.999999997871052
            -12.99999999983939
            -13.999999999988548
            -14.000000000010768
            -15.00000000000072
            -1e-320
            -5e-324
        ]
        lnGamma

    unary
        "gammaCases"
        [
            1e-300
            1e-08
            0.001
            0.1
            0.5
            1.5
            2.5
            3.7
            7.9
            10.1
            33.3
            100.5
            170.5
            171.6
            -0.5
            -1.5
            -2.75
            -10.3
            -100.7
            -150.3
        ]
        gammaValue

    unary
        "digammaCases"
        [
            1e-08
            0.01
            0.5
            1.0
            1.4616321449683622
            1.5
            2.0
            2.5
            7.9
            10.0
            100.5
            1000000.0
            1000000000000000.0
            -0.5
            -2.3
            -10.7
            -1000000000.9521098
        ]
        digamma

    betaCases
        "betaCases"
        [
            (0.5, 0.5)
            (1.0, 1.0)
            (2.0, 3.0)
            (0.001, 0.001)
            (0.1, 10.0)
            (10.5, 20.25)
            (8.0, 8.0)
            (7.9, 8.1)
            (100.0, 200.0)
            (1000000.0, 4.0)
            (3.5, 100000.0)
            (1000.0, 0.01)
        ]

    betaCases
        "betaLargeCases"
        [
            (285012.3312716716, 54.57821217759673)
            (56.66781809454644, 409868.9057467205)
            (221798.3284124938, 57.378267480692294)
            (163.29755153612564, 2693.0586087351535)
            (34.62098830767503, 32691.762932782338)
            (90.80721825997759, 41402.73972602267)
            (194.49704136848504, 1057.1279356594662)
            (338.87483434172145, 636.8072643768838)
        ]

    cases
        "logFactorialCases"
        "(int * float)"
        [
            for n in [ 0; 1; 2; 10; 20; 21; 100; 1000; 1000000; 2147483647 ] ->
                [ string n; value (fun c -> logFactorial c n) ]
        ]

    cases
        "logChooseCases"
        "(int * int * float)"
        [
            for n, k in
                [
                    (0, 0)
                    (5, 0)
                    (5, 5)
                    (10, 3)
                    (50, 25)
                    (1000, 500)
                    (1000000, 3)
                    (1000000, 999997)
                    (2147483647, 2)
                ] -> [ string n; string k; value (fun c -> logChoose c n k) ]
        ]

    unary "log1pCases" [ -0.5; -0.9; -1e-3 ] (fun c x -> c.Ln(c.One + x))
    unary "expm1Cases" [ -0.5; -5. ] (fun c x -> c.Exp(x) - c.One)
    String.concat "\n" lines
