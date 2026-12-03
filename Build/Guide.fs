module Build.Guide

open System
open System.IO
open System.Text.RegularExpressions

let private indent (s: string) = s.Length - s.TrimStart().Length

let private body (tests: string array) name =
    let header = "test \"" + name + "\" {"

    match tests |> Array.indexed |> Array.filter (fun (_, line) -> line.Trim() = header) with
    | [| start, line |] ->
        let spaces = indent line
        let closing = String(' ', spaces) + "}"

        tests[start + 1 ..]
        |> Array.tryFindIndex ((=) closing)
        |> Option.map (fun count ->
            tests[start + 1 .. start + count]
            |> Array.map (fun line ->
                if String.IsNullOrWhiteSpace line then
                    ""
                else
                    line.Substring(min line.Length (spaces + 4)).TrimEnd()))
    | _ -> None

let verify root =
    let guide = File.ReadAllLines(Path.Combine(root, "docs/GUIDE.md"))

    let tests =
        File.ReadAllLines(Path.Combine(root, "tests/Ranvier.Science.Tests/GuideTests.fs"))

    let problems = ResizeArray<string>()
    let mutable count = 0

    for index in 0 .. guide.Length - 1 do
        let m = Regex.Match(guide[index], "^Test: \"(.+)\" in ")

        if m.Success then
            count <- count + 1
            let name = m.Groups[1].Value
            let mutable first = index + 1

            while first < guide.Length && String.IsNullOrWhiteSpace guide[first] do
                first <- first + 1

            match body tests name with
            | None -> problems.Add($"No test named {name} in GuideTests.fs")
            | Some _ when first = guide.Length || guide[first].Trim() <> "```fsharp" ->
                problems.Add($"Missing F# block for {name} in GUIDE.md")
            | Some expected ->
                let block =
                    guide[first + 1 ..]
                    |> Array.takeWhile (fun s -> s.Trim() <> "```")
                    |> Array.map (fun s -> s.TrimEnd())

                let offsets =
                    block |> Array.filter (String.IsNullOrWhiteSpace >> not) |> Array.map indent

                let cut = if Array.isEmpty offsets then 0 else Array.min offsets

                let actual =
                    block |> Array.map (fun s -> if s.Length = 0 then "" else s.Substring(cut))

                if actual <> expected then
                    problems.Add($"Guide and test differ for {name}")

    if count <> 12 then
        problems.Add($"Expected 12 guide snippets, found {count}")

    if problems.Count > 0 then
        failwith (String.concat Environment.NewLine problems)

    $"{count} snippets match"
