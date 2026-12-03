module Build.Release

open System
open System.IO
open Ranvier.Build

let commands =
    command "publish-artifacts" {
        stage "validate and publish the downloaded packages" {
            let! directory = Opt.string "--directory" |> Opt.def "packages"
            and! dry = Opt.flag "--dry-run"

            proc {
                let! ctx = Proc.context
                let folder = Path.GetFullPath(directory, ctx.WorkDir)

                let files =
                    Directory.GetFiles(folder, "*.nupkg", SearchOption.TopDirectoryOnly)
                    |> Array.map (fun f -> Path.GetRelativePath(folder, f))
                    |> Array.sort
                    |> List.ofArray

                if files.IsEmpty then
                    failwith ("No package artifacts in " + folder)

                let expected =
                    [
                        for family in [ "Ranvier.Numerics"; "Ranvier.Quantities"; "Ranvier.Statistics" ] do
                            for suffix in [ ""; ".Traced" ] do
                                let prefix = family + suffix + "."

                                match
                                    files
                                    |> List.filter (fun f ->
                                        f.StartsWith(prefix, StringComparison.Ordinal)
                                        && f.Length > prefix.Length
                                        && Char.IsAsciiDigit f[prefix.Length])
                                with
                                | [ file ] -> yield file
                                | _ -> failwith ("Expected one package for " + family + suffix)
                    ]

                if List.sort expected <> files then
                    failwith ("Unexpected packages: " + String.concat ", " files)

                for file in expected do
                    if dry then
                        ctx.WriteLine file
                    else
                        let key = Environment.GetEnvironmentVariable "NUGET_API_KEY"

                        if String.IsNullOrWhiteSpace key then
                            failwith "NUGET_API_KEY is required for publishing."

                        do!
                            Cmd.exec
                                "dotnet"
                                [
                                    "nuget"
                                    "push"
                                    Path.Combine(folder, file)
                                    "--source"
                                    "https://api.nuget.org/v3/index.json"
                                    "--skip-duplicate"
                                    "--api-key"
                                ]
                            |> Cmd.secretArg key
                            |> Proc.run
            }
        }
    }
