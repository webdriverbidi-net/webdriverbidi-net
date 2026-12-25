; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 0.0.46

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI001 | Usage       | Error    | BiDiDriver001_ModuleRegistrationAfterStartAnalyzer
BIDI002 | Usage       | Error    | BiDiDriver002_EventRegistrationAfterStartAnalyzer
BIDI003 | Usage       | Error    | BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer
BIDI004 | Design      | Info     | BiDiDriver004_CancellationTokenSuggestionAnalyzer
BIDI005 | Usage       | Warning  | BiDiDriver005_MissingEventSubscriptionAnalyzer
BIDI006 | Usage       | Warning  | BiDiDriver006_ObserverDisposalAnalyzer
BIDI007 | Performance | Warning  | BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer
BIDI008 | Usage       | Warning  | BiDiDriver008_UnsafeEvaluateResultCastAnalyzer
BIDI009 | Usage       | Error    | BiDiDriver009_CommandExecutionBeforeStartAnalyzer
BIDI010 | Reliability | Error    | BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer
BIDI011 | Usage       | Warning  | BiDiDriver011_EventObserverCheckpointMisuseAnalyzer
BIDI012 | Design      | Info     | BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer
BIDI013 | Reliability | Warning  | BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer
BIDI014 | Usage       | Warning  | BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer
BIDI015 | Usage       | Warning  | BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer
BIDI016 | Reliability | Warning  | BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer
BIDI017 | Usage       | Warning  | BiDiDriver017_NullableListAddAnalyzer

## Release 0.0.47

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI018 | Usage       | Warning  | BiDiDriver018_UnsafeRemoteValueValueAsAnalyzer

## Release 0.0.48

### Removed Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI018 | Usage       | Warning  | BiDiDriver018_UnsafeRemoteValueValueAsAnalyzer

## Release 0.0.50

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI019 | Usage       | Warning  | BiDiDriver019_UnsetCheckpointWithoutGetTasksAnalyzer

## Release 0.0.51

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI020 | Usage       | Error    | BiDiDriver020_CaptureSessionNotStartedAnalyzer
BIDI021 | Usage       | Warning  | BiDiDriver021_CaptureSessionOpenedButNeverReadAnalyzer
BIDI022 | Reliability | Warning  | BiDiDriver022_AdditionalDataMutationAnalyzer

### Removed Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI011 | Usage       | Warning  | BiDiDriver011_EventObserverCheckpointMisuseAnalyzer
BIDI019 | Usage       | Warning  | BiDiDriver019_UnsetCheckpointWithoutGetTasksAnalyzer

## Release 0.0.53

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI023 | Reliability | Warning  | BiDiDriver023_ModuleCommandInEventHandlerAnalyzer

## Release 0.0.56

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI024 | Usage       | Error    | BiDiDriver024_DuplicateStartAsyncAnalyzer
BIDI025 | Reliability | Warning  | BiDiDriver025_AsyncVoidEventHandlerAnalyzer
BIDI026 | Usage       | Error    | BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer
BIDI027 | Usage       | Error    | BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer
BIDI028 | Usage       | Warning  | BiDiDriver028_SpecRangeValueOutOfRangeAnalyzer

## Release 0.0.58

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI029 | Usage       | Error    | BiDiDriver029_DriverUseAfterDisposalAnalyzer
BIDI030 | Usage       | Warning  | BiDiDriver030_DuplicateCaptureSessionAnalyzer
BIDI031 | Design      | Info     | BiDiDriver031_DiscardedObserverResultAnalyzer

## Release 0.0.62

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI032 | Usage       | Warning  | BiDiDriver032_ConnectionDataReceivedObserverAnalyzer
BIDI033 | Usage       | Error    | BiDiDriver033_ExtensionDataShadowsPropertyAnalyzer
BIDI034 | Usage       | Warning  | BiDiDriver034_EnvelopeTypeInSerializerContextAnalyzer
BIDI035 | Usage       | Error    | BiDiDriver035_MismatchedToEventArgsTypeAnalyzer
BIDI036 | Usage       | Warning  | BiDiDriver036_InvalidWebSocketConnectionStringAnalyzer
BIDI037 | Usage       | Warning  | BiDiDriver037_UnsettableDeserializedPropertyAnalyzer
BIDI038 | Usage       | Error    | BiDiDriver038_ObserverUseAfterDisposalAnalyzer
BIDI039 | Usage       | Error    | BiDiDriver039_DataCollectorUseAfterDisposalAnalyzer

## Release 0.0.67

### New Rules

Rule ID | Category    | Severity | Notes
--------|-------------|----------|--------------------
BIDI040 | Usage       | Error    | BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer
BIDI041 | Reliability | Warning  | BiDiDriver041_UndisposedDriverResourceAnalyzer
BIDI042 | Reliability | Warning  | BiDiDriver042_UnregisteredSerializableTypeAnalyzer
BIDI043 | Reliability | Warning  | BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer
BIDI044 | Reliability | Warning  | BiDiDriver044_SubscriptionBeforeObserverAnalyzer
BIDI045 | Reliability | Warning  | BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer
