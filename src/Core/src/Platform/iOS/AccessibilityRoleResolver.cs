using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UIKit;

namespace Microsoft.Maui.Platform
{
	internal enum AccessibilityRole
	{
		Baseline,
		Element,
		SemanticContainer,
		NotElement,
		NativeOverride,
	}

	internal static class AccessibilityRoleResolver
	{
		static readonly ConditionalWeakTable<UIView, State> s_states = new();

		sealed class State
		{
			public bool? IsInAccessibleTree;
			public bool? ExcludedWithChildren;
			public bool HasActivationGesture;
			public bool? DefaultIsAccessibilityElement;
			public bool? DefaultAccessibilityElementsHidden;
			public bool AddedHeaderTrait;
		}

		internal static void SetIsInAccessibleTree(UIView platformView, IView? view, bool? value)
		{
			if (GetState(platformView, value.HasValue) is State state)
			{
				state.IsInAccessibleTree = value;
				Apply(platformView, view, state);
			}
		}

		internal static void SetExcludedWithChildren(UIView platformView, bool? value)
		{
			if (GetState(platformView, value.HasValue) is not State state)
			{
				return;
			}

			state.ExcludedWithChildren = value;

			if (value is bool hidden)
			{
				state.DefaultAccessibilityElementsHidden ??= platformView.AccessibilityElementsHidden;
				platformView.AccessibilityElementsHidden = hidden;
			}
			else if (state.DefaultAccessibilityElementsHidden is bool defaultHidden)
			{
				platformView.AccessibilityElementsHidden = defaultHidden;
				state.DefaultAccessibilityElementsHidden = null;
			}
		}

		internal static void SetHasActivationGesture(UIView platformView, IView? view, bool value)
		{
			if (GetState(platformView, value) is State state && state.HasActivationGesture != value)
			{
				state.HasActivationGesture = value;
				Apply(platformView, view, state);
			}
		}

		internal static void UpdateSemantics(UIView platformView, IView? view)
		{
			if (GetState(platformView, view?.Semantics is not null) is State state)
			{
				Apply(platformView, view, state);
			}
		}

		internal static bool IsTracked(UIView platformView) => s_states.TryGetValue(platformView, out _);

		internal static bool ResolveContainerIsAccessibilityElement(UIView container) =>
			!HasAccessibleDescendant(container);

		static State? GetState(UIView platformView, bool create)
		{
			if (s_states.TryGetValue(platformView, out var state))
			{
				return state;
			}

			return create ? s_states.GetValue(platformView, _ => new State()) : null;
		}

		static void Apply(UIView platformView, IView? view, State state)
		{
			var role = Resolve(platformView, view, state);

			if (platformView is MauiView mauiView)
			{
				mauiView.DeferAccessibilityElementToContent = role == AccessibilityRole.SemanticContainer;
			}

			switch (role)
			{
				case AccessibilityRole.Element:
					WriteIsAccessibilityElement(platformView, state, true);
					break;
				case AccessibilityRole.NotElement:
					WriteIsAccessibilityElement(platformView, state, false);
					break;
				case AccessibilityRole.SemanticContainer:
				case AccessibilityRole.Baseline:
					RestoreIsAccessibilityElement(platformView, state);
					break;
				case AccessibilityRole.NativeOverride:
					if (platformView is MauiView { NativeAccessibilityElementOverride: bool nativeValue } nativeView)
					{
						nativeView.SetAccessibilityElementFromResolver(nativeValue);
						state.DefaultIsAccessibilityElement = null;
					}
					break;
			}

			var target = platformView is UISearchBar searchBar ? searchBar.GetSearchTextField() : platformView;
			if (target is null)
				return;

			bool isAccessibilityElement = role switch
			{
				AccessibilityRole.Element => true,
				AccessibilityRole.NotElement => false,
				AccessibilityRole.SemanticContainer => ResolveContainerIsAccessibilityElement(platformView),
				_ => target.IsAccessibilityElement,
			};
			UpdateSemanticsHeading(platformView, view?.Semantics, isAccessibilityElement);
		}

		internal static void UpdateSemanticsHeading(UIView platformView, Semantics? semantics, bool isAccessibilityElement)
		{
			if (!s_states.TryGetValue(platformView, out var state))
				return;

			var target = platformView is UISearchBar searchBar ? searchBar.GetSearchTextField() : platformView;
			if (target is null)
				return;

			bool hasHeader = (target.AccessibilityTraits & UIAccessibilityTrait.Header) != 0;
			if (semantics?.IsHeading == true && isAccessibilityElement)
			{
				if (!hasHeader)
				{
					target.AccessibilityTraits |= UIAccessibilityTrait.Header;
					state.AddedHeaderTrait = true;
				}
			}
			else if (state.AddedHeaderTrait)
			{
				target.AccessibilityTraits &= ~UIAccessibilityTrait.Header;
				state.AddedHeaderTrait = false;
			}
		}

		static AccessibilityRole Resolve(UIView platformView, IView? view, State state)
		{
			if (state.IsInAccessibleTree is bool inTree)
			{
				return inTree ? AccessibilityRole.Element : AccessibilityRole.NotElement;
			}

			if (platformView is MauiView { NativeAccessibilityElementOverride: not null })
			{
				return AccessibilityRole.NativeOverride;
			}

			if (IsHandlerOwned(platformView))
			{
				return AccessibilityRole.Baseline;
			}

			if (!HasLabelOrHint(view?.Semantics))
			{
				return AccessibilityRole.Baseline;
			}

			if (platformView is MauiView && view is ILayout or IContentView)
			{
				return AccessibilityRole.SemanticContainer;
			}

			return AccessibilityRole.Element;
		}

		static bool IsHandlerOwned(UIView platformView) =>
			platformView is SemanticSwitchContentView
			|| platformView is UISearchBar
			|| (platformView is UIControl && platformView is not UIStepper && platformView is not UIPageControl);

		static bool HasLabelOrHint(Semantics? semantics) =>
			semantics is not null
			&& (!string.IsNullOrWhiteSpace(semantics.Description) || !string.IsNullOrWhiteSpace(semantics.Hint));

		static void WriteIsAccessibilityElement(UIView platformView, State state, bool value)
		{
			state.DefaultIsAccessibilityElement ??= platformView.IsAccessibilityElement;

			if (platformView is MauiView mauiView)
			{
				mauiView.SetAccessibilityElementFromResolver(value);
			}
			else
			{
				platformView.IsAccessibilityElement = value;
			}
		}

		static void RestoreIsAccessibilityElement(UIView platformView, State state)
		{
			if (state.DefaultIsAccessibilityElement is bool defaultValue)
			{
				if (platformView is MauiView mauiView)
				{
					mauiView.SetAccessibilityElementFromResolver(defaultValue);
				}
				else
				{
					platformView.IsAccessibilityElement = defaultValue;
				}

				state.DefaultIsAccessibilityElement = null;
			}
		}

		static bool HasAccessibleDescendant(UIView container)
		{
			var pending = new Stack<UIView>();
			foreach (var subview in container.Subviews)
			{
				pending.Push(subview);
			}

			while (pending.Count > 0)
			{
				var view = pending.Pop();
				if (view.Hidden || view.AccessibilityElementsHidden)
				{
					continue;
				}

				if (IsAccessible(view))
				{
					return true;
				}

				foreach (var subview in view.Subviews)
				{
					pending.Push(subview);
				}
			}

			return false;
		}

		static bool IsAccessible(UIView view)
		{
			if (s_states.TryGetValue(view, out var state))
			{
				if (state.ExcludedWithChildren == true || state.IsInAccessibleTree == false)
				{
					return false;
				}

				if (state.IsInAccessibleTree == true)
				{
					return true;
				}
			}

			if (view is MauiView { NativeAccessibilityElementOverride: false })
			{
				return false;
			}

			const UIAccessibilityTrait actionableTraits =
				UIAccessibilityTrait.Button | UIAccessibilityTrait.Link | UIAccessibilityTrait.Adjustable;

			if ((view.AccessibilityTraits & actionableTraits) != 0)
			{
				return true;
			}

			if (view is UIControl)
			{
				return true;
			}

			if (view is UITextView textView && textView.Editable)
			{
				return true;
			}

			return state?.HasActivationGesture == true;
		}
	}
}
