// <copyright file="SequentialFixOrder.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

/// <summary>
/// The order in which <see cref="SequentialDocumentFixAllProvider"/> fixes the diagnostics of a document.
/// </summary>
internal enum SequentialFixOrder
{
    /// <summary>
    /// The first diagnostic in the document is fixed first. Right for a fix that inserts before a fixed point,
    /// such as moving a statement before StartAsync, which then keeps the statements it moves in their order.
    /// </summary>
    DocumentOrder,

    /// <summary>
    /// The last diagnostic in the document is fixed first. Right for a fix that inserts directly after a fixed
    /// point, such as moving a command after StartAsync, which would otherwise reverse the statements it moves.
    /// </summary>
    ReverseDocumentOrder,
}
