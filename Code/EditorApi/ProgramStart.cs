// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>How the editor was started, and how it is started anew. Service, which the program itself gives.</summary>
public interface IProgramStart
{
    /// <summary>Only the plugins that come with the editor run this time.</summary>
    bool IsSafe { get; }

    /// <summary>Ends it and begins it anew with the same project, once what is not saved was asked about.</summary>
    /// <param name="isSafe">With its own plugins alone.</param>
    void Again(bool isSafe);
}
