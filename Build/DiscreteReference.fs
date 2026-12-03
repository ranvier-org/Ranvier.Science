module Build.DiscreteReference

open System
open System.Numerics
open Build.DecimalReference

module F = ExactFraction

let private comb n k =
    let mutable v = 1I

    for i in 1 .. min k (n - k) do
        v <- v * bigint (n - i + 1) / bigint i

    v

// All weights in one table share a denominator, including the truncated negative binomial.
let private binomial n p =
    let q = F.ofDouble p
    let a, b = F.numerator q, F.denominator q
    let weights = Array.zeroCreate (n + 1)
    weights[0] <- BigInteger.Pow(b - a, n)

    for k in 1..n do
        weights[k] <- weights[k - 1] * bigint (n - k + 1) * a / (bigint k * (b - a))

    0, weights, BigInteger.Pow(b, n)

let private negWhole r p last =
    let q = F.ofDouble p
    let a, b = F.numerator q, F.denominator q

    0,
    [|
        for k in 0..last ->
            comb (k + r - 1) k
            * BigInteger.Pow(a, r)
            * BigInteger.Pow(b - a, k)
            * BigInteger.Pow(b, last - k)
    |],
    BigInteger.Pow(b, r + last)

let private hyper n s d =
    let lo = max 0 (d - n + s)
    lo, [| for k in lo .. min s d -> comb s k * comb (n - s) (d - k) |], comb n d

let private exactRows prefix (lo, w: bigint[], d) ks =
    let f n = F.toDouble (F.create n d) |> literal

    [
        for k in ks do
            let i = k - lo
            let mass = if i < 0 || i >= w.Length then 0I else w[i]
            let head = Array.sum w[..i]
            yield prefix @ [ string k; f mass; f head; f (d - head) ]
    ]

let private table name types rows =
    [
        yield "let private " + name + ": struct (" + String.concat " * " types + ")[] ="
        yield "    [|"
        for row in rows do
            yield "        struct (" + String.concat ", " row + ")"
        yield "    |]"
        yield ""
    ]

let private poisson (c: Precision) lam k =
    let t = c.FromDouble lam
    let mutable mass = c.Exp(-t)
    let mutable head = mass

    for j in 1..k do
        mass <- c.Mul(mass, t) / bigint j
        head <- head + mass
    // Start independently from the logarithm so the tail check exercises both sums.
    let j = k + 1
    let factorial = Seq.fold (fun a i -> a * bigint (int i)) 1I (seq { 2..j })
    let mutable term = c.Exp(bigint j * c.Ln(t) - t - c.Ln(factorial * c.One))
    let mutable tail = term
    let mutable index = j

    while term <> 0I || float index < lam do
        index <- index + 1
        term <- c.Mul(term, t) / bigint index
        tail <- tail + term

    [ mass; head; tail ]

let private geometric (c: Precision) p k =
    let prob = c.FromDouble p
    let logQ = c.Ln(c.One - prob)
    let sf = c.Exp(bigint (k + 1) * logQ)
    [ c.Mul(prob, c.Exp(bigint (int k) * logQ)); c.One - sf; sf ]

let private logMass (c: Precision) r p (k: int) =
    let rr, pp = c.FromDouble r, c.FromDouble p
    let lg = GammaReference.lnGamma c

    lg (rr + bigint k * c.One) - lg rr - lg (bigint (k + 1) * c.One)
    + c.Mul(rr, c.Ln pp)
    + bigint k * c.Ln(c.One - pp)

let private neg (c: Precision) head r p k =
    let rr, pp = c.FromDouble r, c.FromDouble p

    let next term j =
        c.Mul(c.Mul(term, rr + bigint (int j) * c.One), c.One - pp) / bigint (j + 1)

    if head then
        let mutable mass = c.Exp(c.Mul(rr, c.Ln pp))
        let mutable sum = mass

        for j in 0 .. k - 1 do
            mass <- next mass j
            sum <- sum + mass

        [ mass; sum; c.One - sum ]
    else
        if float k <= (r - 1.) * (1. - p) / p then
            invalidArg "k" "Tail requires k past the mode."

        let mass = c.Exp(logMass c r p k)
        let mutable term = c.Exp(logMass c r p (k + 1))
        let mutable sum = term
        let mutable j = k + 1
        // Bound the unsummed tail by a geometric series using the largest future ratio.
        let tolerance = sum / BigInteger.Pow(10I, max 60 (c.Digits - 320))
        let q = c.One - pp
        let mutable more = true

        while more do
            let ratio = max (q * (rr + bigint j * c.One)) (q * bigint (j + 1) * c.One)
            let unit = bigint (j + 1) * c.One * c.One
            term <- next term j
            j <- j + 1
            sum <- sum + term
            more <- term * ratio > tolerance * (unit - ratio)

        [ mass; c.One - sum; sum ]

let private verified extra calc =
    let run digits =
        let c = Precision(digits + extra)
        calc c |> List.map c.ToDouble

    let values = run 60

    if values <> run 80 then
        failwith "Discrete precision checks disagree."

    List.map literal values

let private checks () =
    let c = Precision(100)

    let check label diff =
        if abs diff > c.One / 10I ** 50 then
            failwith ("Check failed: " + label + ", off by " + string diff + " scaled units.")

    for n, x in [ 3, 2.5; 40, 37. ] do
        let vals = poisson c x (n - 1)
        let a, t = bigint n * c.One, c.FromDouble x
        check "poisson head = gamma Q" (vals[1] - IncompleteReference.gammaQ c a t)
        check "poisson tail = gamma P" (vals[2] - IncompleteReference.gammaP c a t)

    let _, w, d = negWhole 3 0.4 15
    let scaled n = n * c.One / d

    for k in [ 0; 5; 15 ] do
        check "negative binomial mass = exact" ((neg c true 3. 0.4 k)[0] - scaled w[k])

    check "log mass = ln exact" (logMass c 3. 0.4 15 - c.Ln(scaled w[15]))
    check "tail = exact survival" ((neg c false 3. 0.4 15)[2] - scaled (d - Array.sum w))
    let g = geometric c 0.4 7
    let nb = neg c false 1. 0.4 7
    check "geometric mass" (g[0] - nb[0])
    check "geometric survival" (g[2] - nb[2])

let discrete () =
    checks ()
    let i, f = "int", "float"
    let probs = [ f; f; f ]

    let bins name points =
        [
            for n, p, ks in points do
                yield! exactRows [ string n; literal p ] (binomial n p) ks
        ]
        |> table name ([ i; f; i ] @ probs)

    let pois name points =
        [
            for lam, ks in points do
                for k in ks do
                    // The head starts at exp(-lambda); retain its significant digits at lambda=1000.
                    let extra = 24 + int (ceil (lam / log 10.))
                    yield [ literal lam; string k ] @ verified (max extra 330) (fun c -> poisson c lam k)
        ]
        |> table name ([ f; i ] @ probs)

    let hypers name points =
        [
            for n, s, d, ks in points do
                yield! exactRows [ string n; string s; string d ] (hyper n s d) ks
        ]
        |> table name ([ i; i; i; i ] @ probs)

    let nb head r p k =
        [ literal r; literal p; string k ] @ verified 320 (fun c -> neg c head r p k)

    let nbTable name = table name ([ f; f; i ] @ probs)

    DistributionTables.section
        "discrete"
        [
            bins "binomialCases" [ 10, 0.3, [ -1 .. 11 ] ]
            bins "binomialTailCases" [ 1000, 0.5, [ 400; 450; 550; 600 ]; 100, 0.01, [ 0; 3; 5; 10 ] ]
            pois "poissonCases" [ 4., [ 0..20 ] @ [ 40 ]; 1000., [ 900; 1100 ] ]
            nbTable
                "negativeBinomialCases"
                (exactRows [ literal 3.; literal 0.4 ] (negWhole 3 0.4 15) [ 0..15 ]
                 @ [ for k in [ 0; 3; 10 ] -> nb true 2.5 0.4 k ])
            hypers "hypergeometricCases" [ 50, 10, 5, [ 0..5 ]; 1000, 400, 100, [ 20; 40; 60 ] ]
            bins
                "binomialEdgeCases"
                [
                    1, 0.3, [ 0; 1 ]
                    1000, 1e-10, [ 0; 1; 2 ]
                    1000, 0.3, [ 300; 794 ]
                    1000, 0.999, [ 990; 999; 1000 ]
                ]
            pois "poissonEdgeCases" [ 0.001, [ 0; 1; 10 ]; 1000., [ 1000; 2374 ] ]
            table
                "geometricEdgeCases"
                ([ f; i ] @ probs)
                [
                    for p, ks in [ 1e-10, [ 0; 2000000000 ]; 0.999, [ 0; 99 ] ] do
                        for k in ks -> [ literal p; string k ] @ verified 320 (fun c -> geometric c p k)
                ]
            nbTable
                "negativeBinomialEdgeCases"
                [
                    for r, p, ks in
                        [
                            0.5, 0.002, [ 0; 100; 270000 ]
                            100., 0.0909091, [ 1000; 5000 ]
                            0.5, 0.999, [ 0; 1; 5 ]
                            100., 0.999, [ 0; 1; 5 ]
                        ] do
                        for k in ks -> nb (float k <= (r - 1.) * (1. - p) / p) r p k
                ]
            hypers "hypergeometricEdgeCases" [ 1000, 400, 500, [ 149; 200; 284 ]; 1000, 10, 999, [ 9; 10 ] ]
            pois "poissonRegimeCases" [ 300., [ 858; 1040 ]; 1000., [ 2374 ] ]
            nbTable
                "negativeBinomialRegimeCases"
                [ nb false 0.5 0.00272 200000; nb false 0.5 0.00938 60000; nb true 0.5 1e-17 5 ]
        ]

let private testRow (lo, w: bigint[], d) x =
    let i = x - lo

    let both =
        w |> Array.filter (fun m -> m * 10000000I <= w[i] * 10000001I) |> Array.sum

    [ Array.sum w[..i]; Array.sum w[i..]; min d both ]
    |> List.map (fun n -> literal (F.toDouble (F.create n d)))

let private statistic cells =
    cells
    |> List.fold
        (fun sum (o, e) ->
            let delta = F.sub (F.ofInt o) e
            F.add sum (F.div (F.mul delta delta) e))
        F.zero

let private chiRow dof stat =
    let survival (c: Precision) =
        let x = F.numerator stat * c.One / (2I * F.denominator stat)

        if dof % 2 = 0 then
            let mutable term = c.Exp(-x)
            let mutable total = term

            for j in 1 .. dof / 2 - 1 do
                term <- c.Mul(term, x) / bigint j
                total <- total + term

            total
        else
            IncompleteReference.gammaQ c (bigint dof * c.One / 2I) x

    [ literal (F.toDouble stat); literal (DistributionTables.evaluate 24 survival) ]

let counts () =
    let expected a b total =
        F.create (bigint (int a) * bigint (int b)) (bigint (int total))

    let obs, ratios = [ 315; 108; 101; 32 ], [ 9; 3; 3; 1 ]

    let mendel =
        List.map2 (fun o r -> o, expected (List.sum obs) r (List.sum ratios)) obs ratios
        |> statistic

    if mendel <> F.create 196I 417I then
        failwith "Mendel statistic differs from 196/417."

    let independent (rows: int list list) =
        let columns = List.transpose rows |> List.map List.sum
        let total = List.sum columns

        [
            for row in rows do
                for o, c in List.zip row columns -> o, expected (List.sum row) c total
        ]
        |> statistic
        |> chiRow ((rows.Length - 1) * (columns.Length - 1))

    let points =
        [
            7, 20, 0.5
            3, 20, 0.3
            0, 10, 0.2
            10, 10, 0.2
            10, 20, 0.5
            13, 20, 0.5
            9, 10, 0.7
        ]

    let i, f = "int", "float"

    [
        [
            "// ./build.sh reference counts"
            "// binomial: successes, trials, p0, then the Less, Greater and TwoSided p-values"
            "// Fisher: a, b, c, d, then the Less, Greater and TwoSided p-values"
            "// goodness of fit and independence: the statistic, then the chi-squared survival at it"
            ""
        ]
        table
            "binomialTestCases"
            [ i; i; f; f; f; f ]
            [
                for x, n, p in points -> [ string x; string n; literal p ] @ testRow (binomial n p) x
            ]
        table "mendelCase" [ f; f ] [ chiRow 3 mendel ]
        table
            "independenceCases"
            [ f; f ]
            [
                independent [ [ 20; 30; 50 ]; [ 30; 30; 40 ] ]
                independent [ [ 10; 20; 30 ]; [ 20; 20; 20 ]; [ 30; 20; 10 ] ]
            ]
        table "fisherCases" [ i; i; i; i; f; f; f ] [ [ "10"; "2"; "3"; "15" ] @ testRow (hyper 30 12 13) 10 ]
    ]
    |> List.concat
    |> String.concat "\n"
