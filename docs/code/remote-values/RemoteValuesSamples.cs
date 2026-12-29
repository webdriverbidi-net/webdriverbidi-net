// <copyright file="RemoteValuesSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/remote-values.md

#pragma warning disable CS1591, CS0168, CS0219

namespace WebDriverBiDi.Docs.Code.RemoteValues;

using System.Collections.Generic;
using System.Linq;
using WebDriverBiDi;
using WebDriverBiDi.Script;

/// <summary>
/// Snippets for remote values documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class RemoteValuesSamples
{
    /// <summary>
    /// ValueAs with number.
    /// </summary>
    public static async Task ValueAsNumber(
        BiDiDriver driver,
        Target target)
    {
        #region ValueAsNumber
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("42", target, true));

        if (result is EvaluateResultSuccess success)
        {
            RemoteValue remoteValue = success.Result;

            // Convert to long
            long number = remoteValue.As<NumberRemoteValue>();
            Console.WriteLine(number); // 42

            // Can also convert to double
            double doubleNumber = remoteValue.As<NumberRemoteValue>();
            Console.WriteLine(doubleNumber); // 42, because a whole double prints without a decimal point
        }
        #endregion
    }

    /// <summary>
    /// ValueAs with string.
    /// </summary>
    public static async Task ValueAsString(
        BiDiDriver driver,
        Target target)
    {
        #region ValueAsString
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("'Hello, World!'", target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result is StringRemoteValue stringValue)
        {
            string text = stringValue.Value;
            Console.WriteLine(text); // "Hello, World!"
        }
        #endregion
    }

    /// <summary>
    /// ValueAs with boolean.
    /// </summary>
    public static async Task ValueAsBoolean(
        BiDiDriver driver,
        Target target)
    {
        #region ValueAsBoolean
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("true", target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result is BooleanRemoteValue booleanValue)
        {
            bool flag = booleanValue.Value;
            Console.WriteLine(flag); // True
        }
        #endregion
    }

    /// <summary>
    /// Null and undefined check.
    /// </summary>
    public static async Task NullAndUndefined(
        BiDiDriver driver,
        Target target)
    {
        #region NullandUndefined
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("null", target, true));

        if (result is EvaluateResultSuccess success)
        {
            if (success.Result.Type == RemoteValueType.Null || success.Result.Type == RemoteValueType.Undefined)
            {
                Console.WriteLine("Value is null or undefined");
            }
        }
        #endregion
    }

    /// <summary>
    /// Simple object with RemoteValueDictionary.
    /// </summary>
    public static async Task SimpleObject(
        BiDiDriver driver,
        Target target)
    {
        #region SimpleObject
        string script = """
        ({
            name: 'John',
            age: 30,
            active: true
        })
        """;

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        if (result is EvaluateResultSuccess success)
        {
            KeyValuePairCollectionRemoteValue obj = success.Result.As<KeyValuePairCollectionRemoteValue>();

            // Convert to RemoteValueDictionary; extract values with As<T>(). Value is null when
            // the remote end sent the object without its contents, so test before reading it.
            if (obj.Value is RemoteValueDictionary dict)
            {
                Console.WriteLine(dict["name"].As<StringRemoteValue>().Value);   // "John"
                Console.WriteLine(dict["age"].As<NumberRemoteValue>().Value);    // 30
                Console.WriteLine(dict["active"].As<BooleanRemoteValue>().Value); // True
            }
        }
        #endregion
    }

    /// <summary>
    /// Nested objects with RemoteValueDictionary.
    /// </summary>
    public static async Task NestedObjects(
        BiDiDriver driver,
        Target target)
    {
        #region NestedObjects
        string script = """
            ({
                user: {
                    name: 'John',
                    address: {
                        city: 'New York',
                        zip: '10001'
                    }
                }
            })
            """;

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        // Each level is only present if the remote end serialized it, which it stops doing at the
        // object depth limit, so each Value is tested as it is unwrapped.
        if (result is EvaluateResultSuccess success &&
            success.Result is KeyValuePairCollectionRemoteValue dictionaryValue &&
            dictionaryValue.Value is RemoteValueDictionary dict &&
            dict["user"].As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary user &&
            user["address"].As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary address)
        {
            Console.WriteLine(address["city"].As<StringRemoteValue>().Value); // "New York"
        }
        #endregion
    }

    /// <summary>
    /// Array with RemoteValueList.
    /// </summary>
    public static async Task ArrayWithRemoteValueList(
        BiDiDriver driver,
        Target target)
    {
        #region ArraywithRemoteValueList
        string script = "[1, 2, 3, 4, 5]";

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result is CollectionRemoteValue listValue &&
            listValue.Value is RemoteValueList list)
        {
            Console.WriteLine($"Length: {list.Count}"); // 5

            foreach (RemoteValue item in list)
            {
                Console.WriteLine(item.As<NumberRemoteValue>().Value);
            }
        }
        #endregion
    }

    /// <summary>
    /// Array of objects.
    /// </summary>
    public static async Task ArrayOfObjects(
        BiDiDriver driver,
        Target target)
    {
        #region ArrayofObjects
        string script = """
            [
                { name: 'Alice', age: 25 },
                { name: 'Bob', age: 30 },
                { name: 'Charlie', age: 35 }
            ]
        """;

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result is CollectionRemoteValue listValue &&
            listValue.Value is RemoteValueList list)
        {
            foreach (RemoteValue item in list)
            {
                if (item.As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary person)
                {
                    Console.WriteLine($"{person["name"].As<StringRemoteValue>().Value}, age {person["age"].As<NumberRemoteValue>().Value}");
                }
            }
        }
        #endregion
    }

    /// <summary>
    /// ToObject recursive helper for flattening RemoteValue.
    /// </summary>
    #region ToObjectHelper
    static object? ToObject(RemoteValue value)
    {
        return value.Type switch
        {
            RemoteValueType.String => value.As<StringRemoteValue>().Value,
            RemoteValueType.Number => value.As<NumberRemoteValue>().Value,
            RemoteValueType.Boolean => value.As<BooleanRemoteValue>().Value,
            RemoteValueType.Null or RemoteValueType.Undefined => null,
            // Value is null when the remote end sent the object or array by reference, without its
            // contents: a platform object, or a value beyond the serialization depth.
            RemoteValueType.Object => value.As<KeyValuePairCollectionRemoteValue>().Value?
                .ToDictionary(kvp => (string)kvp.Key, kvp => ToObject(kvp.Value)),
            // The keys of a Map can be values of any type, so its entries become a list of pairs.
            RemoteValueType.Map => value.As<KeyValuePairCollectionRemoteValue>().Value?
                .Select(kvp => new KeyValuePair<object?, object?>(kvp.Key is RemoteValue key ? ToObject(key) : kvp.Key, ToObject(kvp.Value)))
                .ToList(),
            RemoteValueType.Array or RemoteValueType.Set => value.As<CollectionRemoteValue>().Value?
                .Select(ToObject)
                .ToList(),
            _ => (value as ValueHoldingRemoteValue)?.ValueObject ?? "(object)"
        };
    }
    #endregion

    /// <summary>
    /// Usage: convert a JavaScript object to Dictionary.
    /// </summary>
    public static void ToObjectUsage(EvaluateResultSuccess success)
    {
        #region ToObjectUsage
        // Usage: convert a JavaScript object to Dictionary<string, object?>
        if (ToObject(success.Result) is Dictionary<string, object?> flat)
        {
            Console.WriteLine($"{flat.Count} properties");
        }
        #endregion
    }

    /// <summary>
    /// Getting element information with NodeProperties.
    /// </summary>
    public static async Task GettingElementInformation(
        BiDiDriver driver,
        Target target)
    {
        #region GettingElementInformation
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "document.querySelector('button')",
                target,
                true));

        if (result is EvaluateResultSuccess success)
        {
            RemoteValue elementRemoteValue = success.Result;
            if (!elementRemoteValue.TryAs(out NodeRemoteValue? element))
            {
                return;
            }

            Console.WriteLine($"Type: {element.Type}"); // Node
            Console.WriteLine($"SharedId: {element.SharedId}");

            // Get node properties; this throws if the remote end sent the node without them
            NodeProperties nodeProps = element.GetNodeProperties();

            Console.WriteLine($"Tag: {nodeProps.LocalName}");
            Console.WriteLine($"Node Type: {nodeProps.NodeType}");
            Console.WriteLine($"Child Count: {nodeProps.ChildNodeCount}");

            // Get attributes
            if (nodeProps.Attributes != null)
            {
                foreach (var attr in nodeProps.Attributes)
                {
                    Console.WriteLine($"  {attr.Key} = {attr.Value}");
                }
            }
        }
        #endregion
    }

    /// <summary>
    /// ToSharedReference for element.
    /// </summary>
    public static async Task ToSharedReference(
        BiDiDriver driver,
        Target target)
    {
        #region ToSharedReference
        // Get element
        EvaluateResult getResult = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "document.querySelector('button')",
                target,
                true));

        if (getResult is EvaluateResultSuccess getSuccess)
        {
            if (!getSuccess.Result.TryAs(out NodeRemoteValue? element))
            {
                return;
            }

            // Create a reference
            SharedReference elementRef = element.ToSharedReference();

            // Use in another script call
            CallFunctionCommandParameters clickParams = new CallFunctionCommandParameters(
                "(element) => element.click()",
                false,
                target);
            clickParams.Arguments.Add(elementRef);

            await driver.Script.CallFunctionAsync(clickParams);
        }
        #endregion
    }

    /// <summary>
    /// LocalValue primitives for CallFunction.
    /// </summary>
    public static async Task LocalValuePrimitives(
        BiDiDriver driver,
        Target target)
    {
        #region LocalValuePrimitives
        CallFunctionCommandParameters parameters = new CallFunctionCommandParameters(
            "(str, num, bool) => console.log(str, num, bool)",
            false,
            target);

        parameters.Arguments.Add(LocalValue.String("Hello"));
        parameters.Arguments.Add(LocalValue.Number(42));
        parameters.Arguments.Add(LocalValue.Boolean(true));

        await driver.Script.CallFunctionAsync(parameters);
        #endregion
    }

    /// <summary>
    /// LocalValue special values.
    /// </summary>
    public static void LocalValueSpecialValues(CallFunctionCommandParameters parameters)
    {
        #region LocalValueSpecialValues
        parameters.Arguments.Add(LocalValue.Null);
        parameters.Arguments.Add(LocalValue.Undefined);

        // Special numbers
        parameters.Arguments.Add(LocalValue.Number(double.PositiveInfinity));
        parameters.Arguments.Add(LocalValue.Number(double.NegativeInfinity));
        parameters.Arguments.Add(LocalValue.Number(double.NaN));
        #endregion
    }

    /// <summary>
    /// LocalValue object.
    /// </summary>
    public static void LocalValueObject(CallFunctionCommandParameters parameters)
    {
        #region LocalValueObject
        Dictionary<string, LocalValue> obj = new Dictionary<string, LocalValue>
        {
            { "name", LocalValue.String("John") },
            { "age", LocalValue.Number(30) },
            { "active", LocalValue.Boolean(true) },
            { "metadata", LocalValue.Object(new Dictionary<string, LocalValue>
                {
                    { "created", LocalValue.Date(DateTime.Now) }
                })
            }
        };

        parameters.Arguments.Add(LocalValue.Object(obj));
        #endregion
    }

    /// <summary>
    /// LocalValue array.
    /// </summary>
    public static void LocalValueArray(CallFunctionCommandParameters parameters)
    {
        #region LocalValueArray
        List<LocalValue> array = new List<LocalValue>
        {
            LocalValue.Number(1),
            LocalValue.Number(2),
            LocalValue.Number(3)
        };

        parameters.Arguments.Add(LocalValue.Array(array));
        #endregion
    }

    /// <summary>
    /// LocalValue Date.
    /// </summary>
    public static void LocalValueDate(CallFunctionCommandParameters parameters)
    {
        #region LocalValueDate
        parameters.Arguments.Add(LocalValue.Date(DateTime.Now));
        parameters.Arguments.Add(LocalValue.Date(new DateTime(2024, 1, 1)));
        #endregion
    }

    /// <summary>
    /// LocalValue RegularExpression.
    /// </summary>
    public static void LocalValueRegExp(CallFunctionCommandParameters parameters)
    {
        #region LocalValueRegExp
        parameters.Arguments.Add(LocalValue.RegExp("\\d+", "g"));
        parameters.Arguments.Add(LocalValue.RegExp("[a-z]+", "i"));
        #endregion
    }

    /// <summary>
    /// Safe type conversion with switch on value.Type.
    /// </summary>
    public static void SafeTypeConversion(EvaluateResultSuccess success)
    {
        #region SafeTypeConversion
        RemoteValue value = success.Result;

        switch (value.Type)
        {
            case RemoteValueType.String:
                string str = value.As<StringRemoteValue>().Value;
                break;

            case RemoteValueType.Number:
                double num = value.As<NumberRemoteValue>().Value;
                break;

            case RemoteValueType.Boolean:
                bool flag = value.As<BooleanRemoteValue>().Value;
                break;

            case RemoteValueType.Object:
                // Null when the remote end sent the object without its contents
                RemoteValueDictionary? obj = value.As<KeyValuePairCollectionRemoteValue>().Value;
                break;

            case RemoteValueType.Array:
                RemoteValueList? list = value.As<CollectionRemoteValue>().Value;
                break;

            case RemoteValueType.Node:
                NodeProperties? node = value.As<NodeRemoteValue>().Value;
                break;

            case RemoteValueType.Null:
            case RemoteValueType.Undefined:
                // Handle null/undefined
                break;
        }
        #endregion
    }

    /// <summary>
    /// Checking for specific types.
    /// </summary>
    public static void CheckingForSpecificTypes(RemoteValue value)
    {
        #region CheckingforSpecificTypes
        // TryAs is the type test as well as the conversion; it returns false for any other type.
        if (value.TryAs(out NodeRemoteValue? nodeValue))
        {
            // It's a DOM element
            SharedReference elementRef = nodeValue.ToSharedReference();
        }
        else if (value.TryAs(out CollectionRemoteValue? listValue))
        {
            // It's an array, whose contents are null if the remote end omitted them
            RemoteValueList? list = listValue.Value;
        }
        #endregion
    }

    /// <summary>
    /// Extract multiple values from object.
    /// </summary>
    public static async Task ExtractMultipleValues(
        BiDiDriver driver,
        Target target)
    {
        #region ExtractMultipleValues
        string script = """
            ({
                title: document.title,
                url: window.location.href,
                linkCount: document.querySelectorAll('a').length,
                ready: document.readyState === 'complete'
            })
            """;

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result is KeyValuePairCollectionRemoteValue dictionaryValue &&
            dictionaryValue.Value is RemoteValueDictionary data)
        {
            string title = data["title"].As<StringRemoteValue>().Value;
            string url = data["url"].As<StringRemoteValue>().Value;
            long linkCount = data["linkCount"].As<NumberRemoteValue>();
            bool ready = data["ready"].As<BooleanRemoteValue>().Value;
        }
        #endregion
    }

    /// <summary>
    /// Element collection - querySelectorAll links.
    /// </summary>
    public static async Task ElementCollection(
        BiDiDriver driver,
        Target target)
    {
        #region ElementCollection
        string script = "Array.from(document.querySelectorAll('a')).map(a => a.href)";

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(script, target, true));

        if (result is EvaluateResultSuccess success &&
            success.Result.As<CollectionRemoteValue>().Value is RemoteValueList links)
        {
            foreach (RemoteValue link in links)
            {
                Console.WriteLine(link.As<StringRemoteValue>().Value);
            }
        }
        #endregion
    }

    /// <summary>
    /// Round-trip element - get element, call function for properties.
    /// </summary>
    public static async Task RoundTripElement(
        BiDiDriver driver,
        Target target)
    {
        #region Round-tripElement
        // Get element
        EvaluateResult getResult = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "document.querySelector('.target')",
                target,
                true));

        if (!getResult.As<EvaluateResultSuccess>().Result.TryAs(out NodeRemoteValue? element))
        {
            return;
        }

        // Get properties from element
        CallFunctionCommandParameters propsParams = new CallFunctionCommandParameters(
            """
            (element) => ({
                tag: element.tagName,
                text: element.textContent,
                visible: element.offsetParent !== null
            })
            """,
            false,
            target);
        propsParams.Arguments.Add(element.ToSharedReference());

        EvaluateResult propsResult = await driver.Script.CallFunctionAsync(propsParams);
        RemoteValueDictionary? props = propsResult.As<EvaluateResultSuccess>().Result
            .As<KeyValuePairCollectionRemoteValue>().Value;
        #endregion
    }
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
#pragma warning restore CS0168 // Variable declared but never used
#pragma warning restore CS0219 // Variable assigned but never used
