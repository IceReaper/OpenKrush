// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Reflection;
using OpenRA.Activities;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public static class ServiceReflection
{
	public static object? Read(object? instance, string name)
	{
		if (instance == null)
		{
			return null;
		}
		Type? type = instance.GetType();
		while (type != null)
		{
			var field = type.GetField(name, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null)
			{
				return field.GetValue(instance);
			}
			type = type.BaseType;
		}
		return null;
	}

	public static T ReadValue<T>(object instance, string name) where T : struct
	{
		return Read(instance, name) is T value ? value : throw new MissingFieldException(instance.GetType().FullName, name);
	}

	public static Activity? Child(Activity activity)
	{
		return (Activity?)Read(activity, "childActivity");
	}

	public static bool Contains(Activity? root, Activity activity)
	{
		if (root == null)
		{
			return false;
		}
		if (root != activity && !Contains(Child(root), activity))
		{
			return Contains(root.NextActivity, activity);
		}
		return true;
	}
}
