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

using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Awsim.Common.Editor
{
  /// <summary>
  /// Puts all native libraries of a Linux player into one folder.
  ///
  /// Unity 6000.3 copies native plugins (libfoo.so) to "&lt;Name&gt;_Data/Plugins/x86_64", but it copies
  /// versioned libraries (libfoo.so.1.2) to "&lt;Name&gt;_Data/Plugins". The libraries find each other only
  /// through their RUNPATH ($ORIGIN), so a versioned library cannot load a dependency from the other folder.
  /// For example, libddsc.so.0 then cannot load libiceoryx_binding_c.so, and the player exits at startup
  /// when RMW_IMPLEMENTATION is rmw_cyclonedds_cpp. Apply() moves the versioned libraries into x86_64.
  ///
  /// Unity copies the versioned libraries after the IPostprocessBuildWithReport callbacks, so Apply() runs
  /// after BuildPipeline.BuildPlayer returns: in AwsimBuild.Build() for batch builds, and in the build
  /// handler below for builds from the Build window.
  /// </summary>
  public static class LinuxPluginLayout
  {
    static readonly Regex _versionedLibrary = new Regex(@"^lib.+\.so\.\d+(\.\d+)*$");

    [InitializeOnLoadMethod]
    static void RegisterBuildWindowHandler()
    {
      BuildPlayerWindow.RegisterBuildPlayerHandler(options =>
      {
        BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(options);
        if (options.target == BuildTarget.StandaloneLinux64)
        {
          Apply(options.locationPathName);
        }
      });
    }

    /// <summary>
    /// Move the versioned libraries of the Linux player at <paramref name="executablePath"/> into Plugins/x86_64.
    /// </summary>
    /// <param name="executablePath">Path of the player executable (&lt;Name&gt;.x86_64).</param>
    /// <returns>Number of moved files.</returns>
    public static int Apply(string executablePath)
    {
      var dataDir = Path.Combine(Path.GetDirectoryName(executablePath), Path.GetFileNameWithoutExtension(executablePath) + "_Data");
      var pluginDir = Path.Combine(dataDir, "Plugins");
      var targetDir = Path.Combine(pluginDir, "x86_64");
      if (!Directory.Exists(pluginDir) || !Directory.Exists(targetDir))
      {
        return 0;
      }

      var moved = 0;
      foreach (var source in Directory.GetFiles(pluginDir))
      {
        var name = Path.GetFileName(source);
        if (!_versionedLibrary.IsMatch(name))
        {
          continue;
        }

        var target = Path.Combine(targetDir, name);
        if (File.Exists(target))
        {
          throw new BuildFailedException($"[LinuxPluginLayout] Cannot move {name}: {target} already exists.");
        }

        File.Move(source, target);
        moved++;
      }

      Debug.Log($"[LinuxPluginLayout] Moved {moved} versioned libraries from {pluginDir} to {targetDir}.");
      return moved;
    }
  }
}
