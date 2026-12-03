module Build.RegressionReference

open Build.DecimalReference
open Build.ExactFraction

let private inverse (matrix: Fraction[][]) =
    let n = matrix.Length

    let rows =
        matrix
        |> Array.mapi (fun i row -> Array.append row (Array.init n (fun j -> if i = j then one else zero)))

    for col in 0 .. n - 1 do
        let pivot = [ col .. n - 1 ] |> List.find (fun i -> rows[i][col] <> zero)
        let temp = rows[col]
        rows[col] <- rows[pivot]
        rows[pivot] <- temp
        let divisor = rows[col][col]
        rows[col] <- rows[col] |> Array.map (fun v -> div v divisor)

        for i in 0 .. n - 1 do
            if i <> col then
                let factor = rows[i][col]
                rows[i] <- Array.map2 (fun v w -> sub v (mul factor w)) rows[i] rows[col]

    rows |> Array.map (Array.skip n)

let private fit columns responses weights =
    let cols = columns |> Array.map (Array.map ofDouble)
    let y, w = Array.map ofDouble responses, Array.map ofDouble weights
    let n, p = y.Length, cols.Length

    let sum indices f =
        Seq.fold (fun total i -> add total (f i)) zero indices

    let obs, terms = [| 0 .. n - 1 |], [| 0 .. p - 1 |]

    let product a b =
        sum obs (fun i -> mul w[i] (mul (a i) (b i)))

    let xtx =
        Array.init p (fun j -> Array.init p (fun k -> product (Array.get cols[j]) (Array.get cols[k])))

    let xty = Array.init p (fun j -> product (Array.get cols[j]) (Array.get y))
    let inv = inverse xtx
    let coeff = Array.init p (fun j -> sum terms (fun k -> mul inv[j].[k] xty[k]))
    let square v = mul v v

    let rss =
        sum obs (fun i -> mul w[i] (square (sub y[i] (sum terms (fun j -> mul coeff[j] cols[j].[i])))))

    let kept = obs |> Array.filter (fun i -> weights[i] > 0.)

    let constant =
        cols
        |> Array.exists (fun col -> col[kept[0]] <> zero && Array.forall (fun i -> col[i] = col[kept[0]]) kept)

    let centre =
        if constant then
            div (sum kept (fun i -> mul w[i] y[i])) (sum kept (Array.get w))
        else
            zero

    let tss = sum kept (fun i -> mul w[i] (square (sub y[i] centre)))
    let dof = kept.Length - p
    let df = ofInt dof
    let variance = div rss df
    let covariance = inv |> Array.map (Array.map (fun v -> mul v variance))
    let r2 = sub one (div rss tss)

    let adjusted =
        sub one (div (mul (sub one r2) (ofInt (kept.Length - (if constant then 1 else 0)))) df)

    let evaluate digits =
        // Fixed-point survival probabilities in the dominant-weight fit require extra fractional places.
        let c = Precision(digits + 180)
        let dec = fun v -> numerator v * c.One / denominator v
        let coefficients = Array.map dec coeff
        let errors = Array.init p (fun j -> c.Sqrt(dec covariance[j].[j]))
        let t = Array.map2 (fun b se -> c.Div(b, se)) coefficients errors
        let student = ContinuousReference.student c (dec df)
        let probabilities = t |> Array.map (fun v -> 2I * student.Survival(abs v))

        [|
            coefficients
            errors
            t
            probabilities
            [| dec r2; dec adjusted; c.Sqrt(dec variance); dec df |]
            covariance |> Array.concat |> Array.map dec
        |]
        |> Array.map (Array.map c.ToDouble)

    let result = evaluate 60

    if result <> evaluate 80 then
        failwith "Regression precision checks disagree on the rounded double."

    result

let generate () =
    ContinuousReference.checkHelpers ()
    let x = [| 1. .. 12. |]
    let ones = Array.create 12 1.
    let x2 = [| 3.; 1.; 4.; 1.; 5.; 9.; 2.; 6.; 5.; 3.; 5.; 8. |]
    let y = [| 6.; 5.; 9.; 7.; 13.; 18.; 11.; 15.; 16.; 13.; 16.; 22. |]

    let models =
        [
            "simple", [| ones[..9]; x[..9] |], y[..9], ones[..9]
            "linear", [| ones; x; x2 |], y, ones
            "noConstant", [| x; x2 |], y, ones
            "weighted", [| ones; x |], y, [| 1.; 2.; 3.; 1.; 2.; 3.; 1.; 2.; 3.; 1.; 2.; 0. |]
            "dominant", [| ones; x |], y, Array.updateAt 0 1e30 ones
        ]

    let noise = [| 0.3; -1.2; 2.1; -0.7; 1.5; -2.2; 0.9; -0.4; 1.8; -1.6; 0.2; 3.1 |]

    let stiff =
        [ 1e15, 1e8; 1e12, 1e10; 1e15, 0.; 1., 1e8; 1e4, 1e4; 1e6, 1e6; 1e8, 1e8 ]

    [
        yield "// ./build.sh reference regression"
        yield "// each model: coefficients, standard errors, t statistics, two-sided p-values, then R-squared, adjusted"
        yield "// R-squared, residual standard error and degrees of freedom, then the covariance row by row"
        yield ""
        for name, cols, responses, weights in models do
            let fields = fit cols responses weights

            for suffix, values in
                Array.zip [| "Coefficients"; "StandardErrors"; "T"; "P"; "Summary"; "Covariance" |] fields do
                yield "let private " + name + suffix + ": float[] ="
                yield "    [|"

                for v in values do
                    yield "        " + literal v

                yield "    |]"
                yield ""
        yield
            "// stiff weights: y = 2 + 0.5 x + noise + offset on (1, x), x = 1..12, formed in doubles as the F# test forms"
        yield
            "// them, weight w on the sixth row and 1 elsewhere; each row: w, offset, then the intercept and slope, their"
        yield
            "// standard errors, t statistics and two-sided p-values, R-squared, adjusted R-squared and residual standard"
        yield "// error"
        yield ""
        yield "let private stiffCases: float[][] ="
        yield "    [|"
        for weight, offset in stiff do
            let responses = Array.map2 (fun v e -> 2. + 0.5 * v + e + offset) x noise
            let fields = fit [| ones; x |] responses (Array.updateAt 5 weight ones)

            let row =
                Array.concat [ [| weight; offset |]; Array.concat fields[..3]; fields[4][..2] ]

            yield "        [| " + (row |> Array.map literal |> String.concat "; ") + " |]"
        yield "    |]"
    ]
    |> String.concat "\n"
