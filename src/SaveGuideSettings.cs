using Game.Settings;
namespace TrafficLightIntoKorea {
public sealed partial class Settings {
 [SettingsUISection("Other","SaveGuide"),SettingsUIMultilineText] public string SaveGuide=>Locale.Active(GetOptionDescLocaleID(nameof(SaveGuide)));
 [SettingsUISection("Other","SaveGuide"),SettingsUIMultilineText] public string SaveFolder=>System.IO.Path.Combine(UnityEngine.Application.persistentDataPath,"ModsData","TrafficLightIntoKorea","IndividualSignals");
 [SettingsUISection("Troubleshooting","Actions"),SettingsUIHideByCondition(typeof(Settings),nameof(NoSaveProblem))] public string SaveProblem=>IndividualSignalData.SaveProblem;
 public bool NoSaveProblem()=>string.IsNullOrEmpty(IndividualSignalData.SaveProblem);
}
}
