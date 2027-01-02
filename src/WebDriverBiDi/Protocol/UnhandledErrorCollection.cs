// <copyright file="UnhandledErrorCollection.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// The collection of unhandled errors in the protocol transport during execution of a WebDriver BiDi session.
/// </summary>
public class UnhandledErrorCollection
{
    private readonly object collectionLock = new();
    private readonly List<UnhandledError> unhandledErrors = [];
    private readonly Dictionary<UnhandledErrorKind, TransportErrorBehavior> errorBehaviors = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="UnhandledErrorCollection"/> class.
    /// </summary>
    public UnhandledErrorCollection()
    {
        this.errorBehaviors[UnhandledErrorKind.ProtocolError] = TransportErrorBehavior.Ignore;
        this.errorBehaviors[UnhandledErrorKind.UnknownMessage] = TransportErrorBehavior.Ignore;
        this.errorBehaviors[UnhandledErrorKind.UnexpectedError] = TransportErrorBehavior.Ignore;
        this.errorBehaviors[UnhandledErrorKind.EventHandlerException] = TransportErrorBehavior.Ignore;
    }

    /// <summary>
    /// Gets or sets a value indicating the behavior for protocol errors: messages recognized as an error response
    /// or as a registered event whose payload cannot be deserialized, and unexpected failures while processing an
    /// incoming message.
    /// </summary>
    public TransportErrorBehavior ProtocolErrorBehavior
    {
        get
        {
            lock (this.collectionLock)
            {
                return this.errorBehaviors[UnhandledErrorKind.ProtocolError];
            }
        }

        set
        {
            lock (this.collectionLock)
            {
                this.errorBehaviors[UnhandledErrorKind.ProtocolError] = value;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating the behavior for unknown messages: messages that cannot be parsed as JSON,
    /// or that are not a command response for a pending command, an error response, or a registered event.
    /// </summary>
    public TransportErrorBehavior UnknownMessageBehavior
    {
        get
        {
            lock (this.collectionLock)
            {
                return this.errorBehaviors[UnhandledErrorKind.UnknownMessage];
            }
        }

        set
        {
            lock (this.collectionLock)
            {
                this.errorBehaviors[UnhandledErrorKind.UnknownMessage] = value;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating the behavior for errors resulting from valid error responses
    /// that do not correspond to a command sent by the user.
    /// </summary>
    public TransportErrorBehavior UnexpectedErrorBehavior
    {
        get
        {
            lock (this.collectionLock)
            {
                return this.errorBehaviors[UnhandledErrorKind.UnexpectedError];
            }
        }

        set
        {
            lock (this.collectionLock)
            {
                this.errorBehaviors[UnhandledErrorKind.UnexpectedError] = value;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating the behavior for errors resulting from unhandled exceptions
    /// in user-defined event handlers for protocol events.
    /// </summary>
    public TransportErrorBehavior EventHandlerExceptionBehavior
    {
        get
        {
            lock (this.collectionLock)
            {
                return this.errorBehaviors[UnhandledErrorKind.EventHandlerException];
            }
        }

        set
        {
            lock (this.collectionLock)
            {
                this.errorBehaviors[UnhandledErrorKind.EventHandlerException] = value;
            }
        }
    }

    /// <summary>
    /// Gets the list of exceptions for the unhandled errors in the collection, across every
    /// error category. An empty collection yields an empty list.
    /// </summary>
    /// <remarks>
    /// The returned list is a snapshot, disconnected from this collection: it is unaffected by errors
    /// added afterwards, and mutating it does not alter the collection. To ask about one
    /// <see cref="TransportErrorBehavior"/> rather than all of them, use
    /// <see cref="TryGetExceptions(TransportErrorBehavior, out IList{Exception})"/> or
    /// <see cref="HasUnhandledErrors(TransportErrorBehavior)"/>.
    /// </remarks>
    public IList<Exception> Exceptions
    {
        get
        {
            lock (this.collectionLock)
            {
                List<Exception> result = new(this.unhandledErrors.Count);
                foreach (UnhandledError error in this.unhandledErrors)
                {
                    result.Add(error.Exception);
                }

                return result;
            }
        }
    }

    /// <summary>
    /// Adds an unhandled error to the collection.
    /// </summary>
    /// <param name="errorType">The type of error to add.</param>
    /// <param name="exception">The exception that causes the unhandled error.</param>
    public void AddUnhandledError(UnhandledErrorKind errorType, Exception exception)
    {
        lock (this.collectionLock)
        {
            if (this.errorBehaviors[errorType] == TransportErrorBehavior.Ignore)
            {
                return;
            }

            this.unhandledErrors.Add(new UnhandledError(errorType, exception));
        }
    }

    /// <summary>
    /// Clears the collection of unhandled errors.
    /// </summary>
    public void ClearUnhandledErrors()
    {
        lock (this.collectionLock)
        {
            this.unhandledErrors.Clear();
        }
    }

    /// <summary>
    /// Gets a value indicating whether the collection contains errors for the specified error behavior.
    /// </summary>
    /// <param name="errorBehavior">The error behavior for which to determine if errors exist.</param>
    /// <returns><see langword="true"/> if the collection contains errors for the specified behavior; otherwise, <see langword="false"/>.</returns>
    public bool HasUnhandledErrors(TransportErrorBehavior errorBehavior)
    {
        return this.TryGetExceptions(errorBehavior, out _);
    }

    /// <summary>
    /// Atomically checks whether the collection contains errors for the specified error behavior,
    /// and if so, returns a snapshot of the matching exceptions.
    /// </summary>
    /// <param name="errorBehavior">The error behavior for which to determine if errors exist.</param>
    /// <param name="exceptions">When this method returns <see langword="true"/>, contains a snapshot of the exceptions; otherwise, an empty, read-only list.</param>
    /// <returns><see langword="true"/> if the collection contains errors for the specified behavior; otherwise, <see langword="false"/>.</returns>
    public bool TryGetExceptions(TransportErrorBehavior errorBehavior, out IList<Exception> exceptions)
    {
        exceptions = Array.Empty<Exception>();
        if (errorBehavior == TransportErrorBehavior.Ignore)
        {
            return false;
        }

        lock (this.collectionLock)
        {
            List<Exception>? result = null;
            foreach (UnhandledError error in this.unhandledErrors)
            {
                if (this.errorBehaviors[error.ErrorType] == errorBehavior)
                {
                    result ??= [];
                    result.Add(error.Exception);
                }
            }

            if (result is null)
            {
                return false;
            }

            exceptions = result;
            return true;
        }
    }

    /// <summary>
    /// Atomically removes the errors for the specified error behavior from the collection, and returns their exceptions.
    /// </summary>
    /// <param name="errorBehavior">The error behavior for which to remove errors.</param>
    /// <param name="exceptions">When this method returns <see langword="true"/>, contains the exceptions removed; otherwise, an empty, read-only list.</param>
    /// <returns><see langword="true"/> if the collection contained errors for the specified behavior; otherwise, <see langword="false"/>.</returns>
    internal bool TryTakeExceptions(TransportErrorBehavior errorBehavior, out IList<Exception> exceptions)
    {
        lock (this.collectionLock)
        {
            if (!this.TryGetExceptions(errorBehavior, out exceptions))
            {
                return false;
            }

            this.unhandledErrors.RemoveAll(error => this.errorBehaviors[error.ErrorType] == errorBehavior);
            return true;
        }
    }

    /// <summary>
    /// Gets the exceptions of the errors whose behavior is <see cref="TransportErrorBehavior.Terminate"/>, and records that
    /// they have been reported. They stay in the collection, since every later command reports them again.
    /// </summary>
    /// <param name="isReportedErrorIncluded"><see langword="false"/> to get only those that have not been reported before.</param>
    /// <returns>The exceptions, or an empty list if there are none.</returns>
    internal IList<Exception> ReportTerminateExceptions(bool isReportedErrorIncluded)
    {
        lock (this.collectionLock)
        {
            List<Exception> exceptions = [];
            foreach (UnhandledError error in this.unhandledErrors)
            {
                if (this.errorBehaviors[error.ErrorType] != TransportErrorBehavior.Terminate)
                {
                    continue;
                }

                if (isReportedErrorIncluded || !error.IsReported)
                {
                    exceptions.Add(error.Exception);
                }

                error.IsReported = true;
            }

            return exceptions;
        }
    }
}
