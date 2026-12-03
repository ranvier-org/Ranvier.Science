module Build.RanksReference

open Build.DecimalReference
open Build.DistributionTables

module Q = Build.ExactFraction

let private checkedRow f =
    let run digits =
        let c = Precision digits
        f c |> List.map c.ToDouble

    let row = run 60

    if run 80 <> row then
        failwith "Independent precision checks disagree on the rounded row."

    row

// Twice the average rank stays integral, including tied groups of even size.
let private twiceRanks values =
    let sorted = List.sort values

    let ranks =
        sorted
        |> List.countBy id
        |> List.mapFold (fun preceding (v, count) -> (v, 2 * preceding + count + 1), preceding + count) 0
        |> fst
        |> Map.ofList

    values |> List.map (fun v -> ranks[v])

let private ties f values =
    values |> List.countBy id |> List.sumBy (snd >> f)

let private tieSum values = ties (fun t -> t * t * t - t) values

let private rankRow (twiceStatistic: int) fourMean (varianceNumerator: int) (varianceDenominator: int) =
    checkedRow (fun c ->
        let sigma = c.Sqrt(bigint varianceNumerator * c.One / bigint varianceDenominator)
        let delta = 2 * twiceStatistic - fourMean

        let z correction =
            c.Div(bigint (delta - 2 * correction) * c.One / 4I, sigma)

        let sf = NormalReference.survival c

        [
            bigint twiceStatistic * c.One / 2I
            sf (-(z -1))
            sf (z 1)
            min c.One (2I * sf (abs (z (sign delta))))
        ])

let private mannWhitney xs ys =
    let nx, ny = List.length xs, List.length ys
    let n = nx + ny
    let ranks = twiceRanks (xs @ ys)
    let twiceU = (List.take nx ranks |> List.sum) - nx * (nx + 1)
    rankRow twiceU (2 * nx * ny) (nx * ny * ((n + 1) * n * (n - 1) - tieSum ranks)) (12 * n * (n - 1))

let private wilcoxon differences =
    let kept = List.filter ((<>) 0.) differences
    let n = kept.Length
    let ranks = twiceRanks (List.map abs kept)
    let twiceV = List.map2 (fun d r -> if d > 0. then r else 0) kept ranks |> List.sum
    rankRow twiceV (n * (n + 1)) (2 * n * (n + 1) * (2 * n + 1) - tieSum ranks) 48

let private kolmogorov (c: Precision) theta lambda =
    let square = c.Mul(lambda, lambda)

    let coefficient =
        if theta then
            c.Div(c.Mul(c.Pi, c.Pi), 8I * square)
        else
            2I * square

    let rec sum k total =
        let index = if theta then 2I * k - 1I else k
        let term = c.Exp(-index * index * coefficient)
        let next = if theta || k % 2I = 1I then total + term else total - term

        if term = 0I || term < c.One / pown 10I 60 then
            next
        else
            sum (k + 1I) next

    let total = sum 1I 0I

    if theta then
        c.One - c.Mul(c.Div(c.Sqrt(2I * c.Pi), lambda), total)
    else
        2I * total

let private checkKolmogorov () =
    let c = Precision 80

    for hundredths in [ 50; 118; 150; 300 ] do
        let lambda = bigint hundredths * c.One / 100I

        if abs (kolmogorov c false lambda - kolmogorov c true lambda) > c.One / pown 10I 50 then
            failwith $"Kolmogorov series disagree at {lambda} (scaled)."

    for i in 0..5960 do
        let lambda = 0.04 + float i * 0.001
        let theta = lambda < 1.18
        let coefficient = System.Math.PI ** 2. / (8. * lambda * lambda)

        let term k =
            if theta then
                exp (-float(pown (2 * k - 1) 2) * coefficient)
            else
                exp (-2. * float k * float k * lambda * lambda)

        let rec check k total =
            let next =
                if theta || k % 2 = 1 then
                    total + term k
                else
                    total - term k

            if term (k + 1) > (2. ** -53.) * next then
                if k = 3 then
                    failwith $"Kolmogorov series needs more than three terms at {lambda}."

                check (k + 1) next

        check 1 0.

let private ksRow ratio gap =
    let scale (c: Precision) q = Q.numerator q * c.One / Q.denominator q

    let probability =
        evaluate 0 (fun c -> kolmogorov c false (c.Mul(c.Sqrt(scale c ratio), scale c gap)))

    [ Q.toDouble gap; probability ]

let private ksOne values =
    let n = Q.ofInt (List.length values)
    let empirical count = Q.div (Q.ofInt count) n

    let gap =
        values
        |> List.sort
        |> List.mapi (fun i x ->
            let f = Q.ofDouble (max 0. (min 1. x))
            [ Q.sub (empirical (i + 1)) f; Q.sub f (empirical i) ])
        |> List.concat
        |> List.reduce (fun a b -> if Q.compare a b >= 0 then a else b)

    ksRow n gap

let private ksTwo xs ys =
    let n, m = List.length xs, List.length ys
    let count v = List.filter ((>=) v) >> List.length

    let gap =
        xs @ ys |> List.map (fun v -> abs (m * count v xs - n * count v ys)) |> List.max

    ksRow (Q.create (bigint (n * m)) (bigint (n + m))) (Q.create (bigint gap) (bigint (n * m)))

let ranks () =
    checkKolmogorov ()
    let x, y = [ 1.1; 2.2; 2.2; 3.5; 4.0 ], [ 2.2; 3.0; 5.1; 6.3; 6.3; 7.0 ]

    let differences =
        [
            [ -1.2; -2.4; -1.3; -1.3; 0.; -1.; -1.8; -0.8; -4.6; -1.4 ]
            [ 1.5; -0.5; 2.; 3.; -1.; 2.5; 4.; 0.; 3.5 ]
            [ 3.; -1.; -2. ]
        ]

    String.concat
        "\n"
        ([
            "// ./build.sh reference ranks"
            "// Mann-Whitney and Wilcoxon: the statistic, then the Less, Greater and TwoSided p-values"
            "// Kolmogorov-Smirnov: D, then the p-value Q(lambda), lambda = sqrt(n) D or sqrt(n m / (n + m)) D"
            ""
         ]
         @ emit "mannWhitneyCases" [ mannWhitney x y; mannWhitney y x; mannWhitney [ 1.; 4. ] [ 2.; 3. ] ]
         @ emit "wilcoxonCases" (List.map wilcoxon differences)
         @ emit "ksOneSampleCases" (List.map ksOne [ [ 0.1; 0.4; 0.7 ]; [ 0.; 0.173 ]; [ 0.; 0.158 ] ])
         @ emit "ksTwoSampleCases" [ ksTwo [ 1..4 ] [ 3..7 ]; ksTwo [ 1..6 ] [ 7..12 ] ])

let private pearson (xs: int list) (ys: int list) =
    let n = List.length xs

    let moment a b =
        n * (List.map2 (*) a b |> List.sum) - List.sum a * List.sum b

    let cross = moment xs ys
    let numerator = pown (bigint cross) 2
    let denominator = bigint (moment xs xs) * bigint (moment ys ys)
    let df = bigint (n - 2)

    checkedRow (fun c ->
        let signedRoot a b =
            bigint (sign cross) * c.Sqrt(a * c.One / b)

        let r = signedRoot numerator denominator
        let t = signedRoot (df * numerator) (denominator - numerator)
        let student = ContinuousReference.student c (df * c.One)
        let less, greater = student.Cdf t, student.Survival t
        [ r; t; less; greater; 2I * min less greater ])

let private kendall xs ys =
    let points = List.zip xs ys |> List.toArray
    let n = points.Length
    let mutable score = 0

    for i in 0 .. n - 1 do
        for j in i + 1 .. n - 1 do
            let x, y = points[i]
            let u, v = points[j]
            score <- score + compare x u * compare y v

    let pairs t = t * (t - 1)
    let triples t = pairs t * (t - 2)
    let weighted t = pairs t * (2 * t + 5)
    let m = pairs n
    let px, py = ties pairs xs, ties pairs ys
    // Common denominator for all three tie-corrected variance terms.
    let den = 18 * m * (n - 2)

    let num =
        (weighted n - ties weighted xs - ties weighted ys) * m * (n - 2)
        + 9 * px * py * (n - 2)
        + 2 * ties triples xs * ties triples ys

    checkedRow (fun c ->
        let scaled = bigint score * c.One
        let tau = c.Div(scaled, c.Sqrt(bigint ((m - px) * (m - py) / 4) * c.One))
        let z = c.Div(scaled, c.Sqrt(bigint num * c.One / bigint den))
        let sf = NormalReference.survival c
        [ tau; z; sf (-z); sf z; 2I * sf (abs z) ])

let correlation () =
    ContinuousReference.checkHelpers ()
    let x, y = [ 1..8 ], [ 2; 1; 4; 3; 7; 8; 6; 5 ]
    let tx, ty = [ 1; 2; 2; 3; 4; 5; 5; 6 ], [ 1; 3; 2; 2; 5; 4; 6; 6 ]

    String.concat
        "\n"
        ([
            "// ./build.sh reference correlation"
            "// each row: the correlation, the statistic (t on n - 2 degrees of freedom, or z for Kendall), then the"
            "// Less, Greater and TwoSided p-values"
            ""
         ]
         @ emit "pearsonCases" [ pearson x y ]
         @ emit "spearmanTiedCases" [ pearson (twiceRanks tx) (twiceRanks ty) ]
         @ emit "kendallCases" [ kendall x y ]
         @ emit "kendallTiedCases" [ kendall tx ty ])
