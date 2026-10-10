// IMPORTANT: This script must comply with GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsTechnicalTechnique.md and folder placement rules in GeurtsGameForgeCommandments/GeurtsTechniques/GeurtsFolderStructureTechnique.md.
using Geurts.GameForge.God.Editor;
using UnityEngine;

/// <summary>Supported read-only automation example. Call explicitly from Editor code.</summary>
public static class GeurtsGameForgeSaveandLoadAutomationExample
{
    /// <summary>Returns exact owner source findings for one explicit object, without executing mutations.</summary>
    /// <param name="selected">Caller-supplied Object input selecting the selected for this operation.</param>
    /// <returns>The ForgeOperationResult result of the operation described above; absence and failures retain this owner&apos;s documented contract.</returns>
    public static ForgeOperationResult Inspect(Object selected)
    {
        var request = new ForgeOperationRequest("com.geurts.gameforge.saveload", "inspect_sources", new[] { selected });
        return ForgeOperations.Inspect(request);
    }
}
