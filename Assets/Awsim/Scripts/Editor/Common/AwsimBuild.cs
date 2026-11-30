// Copyright 2025 TIER IV, Inc.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Awsim.Common.Editor
{
    /// <summary>
    /// Batch mode entry points that build the AWSIM demo player for URP or HDRP.
    ///
    /// Run the two steps in separate Editor processes. The define symbols change in step 1,
    /// and the Editor must reload to compile the scripts with the new symbols.
    ///
    ///   1. Unity -batchmode -quit -projectPath . -executeMethod Awsim.Common.Editor.AwsimBuild.Configure -awsimSrp URP
    ///   2. Unity -batchmode -quit -projectPath . -executeMethod Awsim.Common.Editor.AwsimBuild.Build -awsimSrp URP -awsimOutput Builds/AWSIM-Demo-Lightweight
    ///
    /// The output directory gets the player executable "&lt;directory name&gt;.x86_64".
    /// </summary>
    public static class AwsimBuild
    {
        class SrpConfig
        {
            public string Symbol;
            public string AssetPath;
            public string ScenePath;
        }

        static readonly Dictionary<string, SrpConfig> _configs = new Dictionary<string, SrpConfig>
        {
            ["URP"] = new SrpConfig
            {
                Symbol = "URP",
                AssetPath = "Assets/Awsim/Graphics/URP/DefaultUrpAsset.asset",
                ScenePath = "Assets/Awsim/Scenes/AutowareSimulationURPDemo.unity",
            },
            ["HDRP"] = new SrpConfig
            {
                Symbol = "HDRP",
                AssetPath = "Assets/Awsim/Graphics/HDRP/DefaultHdrpAsset.asset",
                ScenePath = "Assets/Awsim/Scenes/AutowareSimulationDemo.unity",
            },
        };

        static readonly NamedBuildTarget _target = NamedBuildTarget.Standalone;

        /// <summary>
        /// Step 1: set the default render pipeline asset and the URP or HDRP define symbol.
        /// </summary>
        public static void Configure()
        {
            try
            {
                var config = GetConfig();

                var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(config.AssetPath);
                if (asset == null)
                {
                    throw new Exception($"RenderPipelineAsset not found at: {config.AssetPath}");
                }

                GraphicsSettings.defaultRenderPipeline = asset;

                PlayerSettings.GetScriptingDefineSymbols(_target, out string[] defines);
                var defineList = new List<string>(defines);
                defineList.RemoveAll(d => d == "URP" || d == "HDRP");
                defineList.Add(config.Symbol);
                PlayerSettings.SetScriptingDefineSymbols(_target, defineList.ToArray());

                AssetDatabase.SaveAssets();
                Debug.Log($"[AwsimBuild] Configured {config.Symbol}: pipeline={config.AssetPath}, defines={string.Join(";", defineList)}");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError($"[AwsimBuild] Configure failed: {e.Message}");
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Step 2: build the Linux player. Fails if step 1 did not run for the same SRP.
        /// </summary>
        public static void Build()
        {
            try
            {
                var config = GetConfig();
                var output = GetArg("-awsimOutput") ?? throw new Exception("Missing argument: -awsimOutput <directory>");

                var pipeline = GraphicsSettings.defaultRenderPipeline;
                var expected = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(config.AssetPath);
                if (pipeline == null || pipeline != expected)
                {
                    throw new Exception($"Default render pipeline is '{(pipeline ? pipeline.name : "none")}', expected '{config.AssetPath}'. Run AwsimBuild.Configure first.");
                }

                PlayerSettings.GetScriptingDefineSymbols(_target, out string[] defines);
                var defineList = new List<string>(defines);
                var other = config.Symbol == "URP" ? "HDRP" : "URP";
                if (!defineList.Contains(config.Symbol) || defineList.Contains(other))
                {
                    throw new Exception($"Define symbols are '{string.Join(";", defines)}', expected '{config.Symbol}' without '{other}'. Run AwsimBuild.Configure first.");
                }

                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(config.ScenePath) == null)
                {
                    throw new Exception($"Scene not found at: {config.ScenePath}");
                }

                var outputDir = Path.GetFullPath(output);
                var name = Path.GetFileName(outputDir.TrimEnd(Path.DirectorySeparatorChar));
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { config.ScenePath },
                    locationPathName = Path.Combine(outputDir, name + ".x86_64"),
                    target = BuildTarget.StandaloneLinux64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                };

                Debug.Log($"[AwsimBuild] Building {config.Symbol}: scene={config.ScenePath}, output={options.locationPathName}");
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                Debug.Log($"[AwsimBuild] Result={summary.result}, errors={summary.totalErrors}, size={summary.totalSize / (1024 * 1024)} MiB, time={summary.totalTime}");

                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError($"[AwsimBuild] Build failed: {e.Message}");
                EditorApplication.Exit(1);
            }
        }

        static SrpConfig GetConfig()
        {
            var srp = GetArg("-awsimSrp") ?? throw new Exception("Missing argument: -awsimSrp URP|HDRP");
            if (!_configs.TryGetValue(srp.ToUpperInvariant(), out var config))
            {
                throw new Exception($"Unknown -awsimSrp value '{srp}'. Use URP or HDRP.");
            }
            return config;
        }

        static string GetArg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
