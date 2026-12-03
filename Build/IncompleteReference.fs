module Build.IncompleteReference

open System
open System.Collections.Concurrent
open System.Numerics
open Build.DecimalReference

let private tables = ConcurrentDictionary<int, (bigint * bigint) array>()
let private logs = ConcurrentDictionary<struct (int * bigint), bigint>()

let private table size =
    tables.GetOrAdd(size, Func<_, _>(ZetaReference.bernoulli))

let private logGammaAt (c: Precision) z =
    if z <= 0I then
        invalidArg "z" "Expected a positive gamma argument."

    let one = c.One

    if z % one = 0I && z / one <= 3000I then
        let factorial =
            seq { 2 .. int (z / one) - 1 } |> Seq.fold (fun p i -> p * bigint i) 1I

        c.Ln(factorial * one)
    else
        let digits = c.Digits
        let terms = max 30 (50 * ((digits + 199) / 200))
        let numbers = table (2 * terms + 2)

        let coeff k =
            let a, b = numbers[2 * k]
            a, b * bigint (2 * k * (2 * k - 1))

        let omittedN, omittedD = coeff (terms + 1)
        let exponent = 2 * terms + 1

        let logBound =
            (BigInteger.Log10(abs omittedN) - BigInteger.Log10(omittedD) + float digits)
            / float exponent

        let minimum = max 40 (int (ceil (10. ** logBound)) + 1)
        let steps = int (max 0I ((bigint minimum * one - z + one - 1I) / one))
        let w = z + bigint steps * one

        if abs omittedN * one >= omittedD * BigInteger.Pow(w / one, exponent) then
            failwith "The first omitted Stirling term exceeds the precision bound."

        let inv = c.Div(one, w)
        let square = c.Mul(inv, inv)
        let mutable series = 0I

        for k in terms .. -1 .. 1 do
            let n, d = coeff k
            series <- n * one / d + c.Mul(square, series)

        let mutable product = one

        for i in 1 .. steps - 1 do
            product <- c.Mul(product, z + bigint i * one)

        let shift = if steps = 0 then 0I else c.Ln(z) + c.Ln(product)

        c.Mul(w - one / 2I, c.Ln(w)) - w + c.Ln(2I * c.Pi) / 2I + c.Mul(inv, series)
        - shift

let private lnGamma (c: Precision) z =
    logs.GetOrAdd(struct (c.Digits, z), Func<_, _>(fun _ -> logGammaAt c z))

let private gammaLower (c: Precision) a x =
    let mutable n, term, sum = 0I, c.One, c.One

    while term <> 0I || 2I * x >= a + (n + 1I) * c.One do
        n <- n + 1I
        term <- term * x / (a + n * c.One)
        sum <- sum + term

    c.Exp(c.Mul(a, c.Ln(x)) - x - lnGamma c (a + c.One) + c.Ln(sum))

let private convert (fromContext: Precision) (toContext: Precision) n = n * toContext.One / fromContext.One

let private guarded (c: Precision) f =
    let inner = Precision(c.Digits + 16)
    convert inner c (f inner (convert c inner))

let gammaP (c: Precision) a x =
    if x = 0I then
        0I
    else
        guarded c (fun inner lift -> gammaLower inner (lift a) (lift x))

let gammaQ (c: Precision) a x =
    if x = 0I then
        c.One
    else
        guarded c (fun inner lift -> inner.One - gammaLower inner (lift a) (lift x))

let private betaLower (c: Precision) a b x =
    let mutable n, term, total = 0I, c.One, c.One

    while term <> 0I do
        term <- term * x * (a + b + n * c.One) / (c.One * (a + (n + 1I) * c.One))
        n <- n + 1I
        total <- total + term

    let exponent =
        c.Mul(a, c.Ln(x)) + c.Mul(b, c.Ln(c.One - x))
        - lnGamma c (a + c.One)
        - lnGamma c b
        + lnGamma c (a + b)

    c.Exp(exponent + c.Ln(total))

let betaInc (c: Precision) a b x =
    if x = 0I || x = c.One then
        x
    else
        guarded c (fun inner lift ->
            if 2I * x <= c.One then
                betaLower inner (lift a) (lift b) (lift x)
            else
                inner.One - betaLower inner (lift b) (lift a) (lift (c.One - x)))

let private exactBinomial (c: Precision) a b (x: float) =
    let bits = BitConverter.DoubleToUInt64Bits x
    let raw = int (bits >>> 52)

    let m =
        bigint ((bits &&& 0x000fffffffffffffUL) ||| (if raw = 0 then 0UL else (1UL <<< 52)))

    let exp = max 1 raw - 1023 - 52
    let p, q = if exp >= 0 then m <<< exp, 1I else m, 1I <<< -exp
    let n = a + b - 1
    let mutable choose, sum = 1I, 0I

    for i in 0..n do
        if i >= a then
            sum <- sum + choose * BigInteger.Pow(p, i) * BigInteger.Pow(q - p, n - i)

        choose <- choose * bigint (n - i) / bigint (i + 1)

    c.ToDouble(sum * c.One / BigInteger.Pow(q, n))

let private checkedValue f =
    let evaluate digits =
        let c = Precision digits
        c.ToDouble(f c)

    let value = evaluate 390

    if value <> evaluate 410 then
        failwith "Independent precision checks disagree for the incomplete function."

    value

let private lines section name (rows: float list list) =
    [
        yield "// ./build.sh reference " + section
        yield ""
        yield "let private " + name + ": (float * float * float * float)[] ="
        yield "    [|"
        for row in rows do
            yield "        " + String.concat ", " (List.map literal row)
        yield "    |]"
        yield ""
    ]

let generateGamma () =
    let rows pairs =
        [
            for a, x in pairs ->
                let value fn =
                    let v = checkedValue (fun (c: Precision) -> fn c (c.FromDouble a) (c.FromDouble x))
                    if v < 1e-300 then 0. else v

                [ a; x; value gammaP; value gammaQ ]
        ]

    let cases =
        [
            (0.5, 0.01)
            (0.5, 0.1)
            (0.5, 2.0)
            (1.0, 1e-05)
            (1.0, 1.0)
            (1.0, 690.0)
            (2.5, 3.0)
            (3.0, 0.5)
            (10.0, 10.0)
            (10.0, 30.0)
            (10.0, 100.0)
            (30.0, 10.0)
            (100.0, 90.0)
            (100.0, 110.0)
            (1000.0, 1000.0)
            (1000.0, 900.0)
            (0.01, 0.001)
            (0.001, 5.0)
            (951.0231977761456, 272.1197103557075)
            (183.62946971865998, 3.2110236532743675)
            (720.8248999971448, 169.1963751588507)
            (999.9999999999999, 2665.0)
            (709.2095670657058, 1809.3012846853007)
            (1e-200, 0.5615)
            (0.2398004852923794, 1.2191387010096424)
            (18.09467398327835, 2.9282007020591715e-15)
            (112.97305207532186, 0.21468962230833327)
            (1.691588477341068e-10, 0.8505543045792839)
            (0.5, 5e-324)
            (5e-324, 0.5)
            (1e-12, 5e-324)
        ]

    String.concat "\n" (lines "incgamma" "incompleteGammaCases" (rows cases))

let generateBeta () =
    let rows triples =
        [
            for a, b, x in triples ->
                let v =
                    checkedValue (fun c -> betaInc c (c.FromDouble a) (c.FromDouble b) (c.FromDouble x))

                if v < 1e-300 then
                    failwith "Incomplete beta value is below the fixture floor."

                if
                    a = floor a
                    && b = floor b
                    && a + b <= 200.
                    && exactBinomial (Precision 410) (int a) (int b) x <> v
                then
                    failwith "Exact binomial sum disagrees with the beta series."

                [ a; b; x; v ]
        ]

    let cases =
        [
            (1.0, 1.0, 0.3)
            (0.5, 0.5, 0.2)
            (2.0, 3.0, 0.4)
            (5.0, 10.0, 0.1)
            (10.0, 5.0, 0.9)
            (0.1, 10.0, 0.01)
            (50.0, 50.0, 0.5)
            (50.0, 60.0, 0.4)
            (200.0, 300.0, 0.4)
            (0.001, 0.001, 0.5)
            (30.0, 2.0, 0.01)
            (1000.0, 1000.0, 0.49)
            (0.5, 1000.0, 0.0001)
            (7.5, 0.25, 0.999)
        ]

    let scan =
        [
            (26.47726446673045, 122.94025167092182, 1.0975185646430612e-11)
            (38.04870023325283, 530.2670642127772, 3.682337338018041e-09)
            (526.934562703818, 377.3827200800417, 0.11432183348485359)
            (648.9439616655302, 0.13591441112284136, 0.3901655144016795)
            (1.33887962351026, 3.0156634547318433, 3.393673180998573e-171)
            (187.03445169233888, 676.1498087962242, 0.21758279285097282)
            (96.77412815163682, 5.399004386837298, 0.9463164204577453)
            (6.729458999421565, 1.0893450340321005, 0.7964308989536404)
            (689.6875600619811, 1.525515418979068e-10, 0.9987418730036892)
            (0.06574199246585886, 0.01713668015682447, 0.524342739714624)
            (802.5335441586208, 364.46238711754455, 0.31261349811999317)
            (12.160964710731095, 36.5970243760941, 7.663753456911437e-19)
            (2.0, 1e-300, 0.9)
            (0.5, 0.5, 5e-324)
            (0.25, 1000.0, 5e-324)
            (1000.0, 1e-10, 0.9999999999999999)
            (1e-10, 1000.0, 1.1102230246251565e-16)
            (5e-324, 1.0, 0.5)
            (999.9999999999999, 1000.0, 0.5)
        ]

    String.concat
        "\n"
        (lines "incbeta" "incompleteBetaCases" (rows cases)
         @ (lines "incbeta" "incompleteBetaScanCases" (rows scan) |> List.skip 2))
