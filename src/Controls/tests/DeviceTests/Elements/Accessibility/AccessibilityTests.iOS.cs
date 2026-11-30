using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// Regression tests for https://github.com/dotnet/maui/issues/34380
	// [iOS] VoiceOver does not correctly describe a View with GestureRecognizers when it has
	// SemanticProperties.Hint and child Labels — should synthesize an accessibility label from
	// children, promote the layout to an accessibility element, and route VoiceOver activation
	// to the layout's TapGestureRecognizer.
	public partial class AccessibilityTests
	{
		[Category(TestCategory.Accessibility)]
		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		public class Issue34380Tests : ControlsHandlerTestBase
		{
			void SetupBuilder()
			{
				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureMauiHandlers(handlers =>
					{
						handlers.AddMauiControlsHandlers();
						handlers.AddHandler(typeof(Window), typeof(WindowHandlerStub));
					});
				});
			}

			[Fact("Layout with Hint and child Labels synthesizes a combined AccessibilityLabel")]
			public async Task LayoutWithHintAndChildLabels_SynthesizesAccessibilityLabel()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				layout.Add(new Label { Text = "First line" });
				layout.Add(new Label { Text = "Second line" });
				SemanticProperties.SetHint(layout, "Activates the action");

				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async (handler) =>
				{
					await Task.Delay(100);

					var platformView = (UIView)layout.Handler.PlatformView;

					Assert.True(platformView.IsAccessibilityElement,
						"Layout with Hint should be promoted to an accessibility element.");

					Assert.False(string.IsNullOrEmpty(platformView.AccessibilityLabel),
						"AccessibilityLabel should be synthesized from child Labels.");

					Assert.Contains("First line", platformView.AccessibilityLabel, StringComparison.Ordinal);
					Assert.Contains("Second line", platformView.AccessibilityLabel, StringComparison.Ordinal);

					Assert.Equal("Activates the action", platformView.AccessibilityHint);

					layout.Children.Clear();
					layout.Add(new Label { Text = "Updated line" });

					Assert.DoesNotContain("First line", platformView.AccessibilityLabel, StringComparison.Ordinal);
					Assert.Contains("Updated line", platformView.AccessibilityLabel, StringComparison.Ordinal);
				});
			}

			[Fact("An explicit Description remains the semantic container's AccessibilityLabel")]
			public async Task LayoutWithDescription_PreservesParentAccessibilityLabelAndHint()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				layout.Add(new Label { Text = "Child text" });
				SemanticProperties.SetDescription(layout, "Parent label");
				SemanticProperties.SetHint(layout, "Parent hint");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (UIView)layout.Handler.PlatformView;
					Assert.True(platformView.IsAccessibilityElement);
					Assert.Equal("Parent label", platformView.AccessibilityLabel);
					Assert.Equal("Parent hint", platformView.AccessibilityHint);
				});
			}

			[Fact("Layout with TapGestureRecognizer (no Hint) sets ShouldGroupAccessibilityChildren")]
			public async Task LayoutWithTapGesture_SetsShouldGroupAccessibilityChildren()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				layout.Add(new Label { Text = "Tap me" });

				var tap = new TapGestureRecognizer();
				layout.GestureRecognizers.Add(tap);

				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async (handler) =>
				{
					await Task.Delay(100);

					var platformView = (UIView)layout.Handler.PlatformView;

					Assert.True(platformView.ShouldGroupAccessibilityChildren,
						"Layout with TapGestureRecognizer should group accessibility children so the tap target is reachable by VoiceOver.");
				});
			}

			[Fact("AccessibilityActivate on a layout with TapGestureRecognizer fires the gesture")]
			public async Task AccessibilityActivate_InvokesTapGesture()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				layout.Add(new Label { Text = "Tap" });
				SemanticProperties.SetHint(layout, "Tap to act");

				bool tapped = false;
				var tap = new TapGestureRecognizer();
				tap.Tapped += (s, e) => tapped = true;
				layout.GestureRecognizers.Add(tap);

				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async (handler) =>
				{
					await Task.Delay(100);

					var platformView = (UIView)layout.Handler.PlatformView;
					var activated = platformView.AccessibilityActivate();

					Assert.True(activated, "AccessibilityActivate should report that the activation was handled.");
					Assert.True(tapped, "TapGestureRecognizer.Tapped should fire when VoiceOver activates the layout.");
				});
			}

			[Fact("Clearing ExcludedWithChildren restores the native value")]
			public async Task ClearingExcludedWithChildren_RestoresNativeValue()
			{
				SetupBuilder();

				var button = new Button();
				var restored = await GetValueAsync<bool, ButtonHandler>(button, handler =>
				{
					handler.PlatformView.AccessibilityElementsHidden = false;
					AutomationProperties.SetExcludedWithChildren(button, true);
					AutomationProperties.SetExcludedWithChildren(button, false);
					button.ClearValue(AutomationProperties.ExcludedWithChildrenProperty);
					return !handler.PlatformView.AccessibilityElementsHidden;
				});

				Assert.True(restored);
			}

			[Fact("An explicitly excluded child does not suppress its labelled parent")]
			public async Task ExplicitlyExcludedButton_DoesNotSuppressParent()
			{
				SetupBuilder();

				var button = new Button();
				AutomationProperties.SetIsInAccessibleTree(button, false);
				var layout = new VerticalStackLayout { Children = { button } };
				SemanticProperties.SetDescription(layout, "Actions");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (UIView)layout.Handler.PlatformView;
					Assert.True(platformView.IsAccessibilityElement);
				});
			}

			[Fact("A native IsAccessibilityElement override survives semantics updates")]
			public async Task NativeAccessibilityElementOverride_SurvivesSemanticsUpdates()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				SemanticProperties.SetDescription(layout, "Actions");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)layout.Handler.PlatformView;
					platformView.IsAccessibilityElement = false;
					SemanticProperties.SetHint(layout, "Activates the action");

					Assert.False(platformView.IsAccessibilityElement);
				});
			}

			[Fact("Clearing an automation override restores the latest native override")]
			public async Task ClearingIsInAccessibleTree_RestoresNativeOverride()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				SemanticProperties.SetDescription(layout, "Actions");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)layout.Handler.PlatformView;
					AutomationProperties.SetIsInAccessibleTree(layout, false);
					platformView.IsAccessibilityElement = true;
					Assert.False(platformView.IsAccessibilityElement);
					layout.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
					Assert.True(platformView.IsAccessibilityElement);

					AutomationProperties.SetIsInAccessibleTree(layout, true);
					platformView.IsAccessibilityElement = false;
					Assert.True(platformView.IsAccessibilityElement);
					layout.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
					Assert.False(platformView.IsAccessibilityElement);
				});
			}

			[Fact("Gesture updates preserve a native Header trait")]
			public async Task GestureUpdates_PreserveNativeHeading()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)layout.Handler.PlatformView;
					platformView.AccessibilityTraits |= UIAccessibilityTrait.Header;
					layout.GestureRecognizers.Add(new TapGestureRecognizer());

					Assert.True((platformView.AccessibilityTraits & UIAccessibilityTrait.Header)
						== UIAccessibilityTrait.Header);
				});
			}

			[Fact("IsInAccessibleTree overrides semantics-driven participation")]
			public async Task IsInAccessibleTreeOverride_SurvivesSemanticsUpdates()
			{
				SetupBuilder();

				var layout = new VerticalStackLayout();
				AutomationProperties.SetIsInAccessibleTree(layout, false);
				SemanticProperties.SetDescription(layout, "Actions");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)layout.Handler.PlatformView;
					Assert.False(platformView.IsAccessibilityElement);

					SemanticProperties.SetHint(layout, "Activates the action");
					Assert.False(platformView.IsAccessibilityElement);
				});
			}

			[Fact("RadioButton accessibility remains handler-owned when semantics are set")]
			public async Task RadioButton_SemanticsPreserveHandlerAccessibilityRole()
			{
				SetupBuilder();

				var radioButton = new RadioButton { Content = "Option" };
				SemanticProperties.SetDescription(radioButton, "Select option");
				var isAccessibilityElement = await GetValueAsync<bool, RadioButtonHandler>(
					radioButton,
					handler => handler.PlatformView.IsAccessibilityElement);

				Assert.True(isAccessibilityElement);
			}

			[Fact("Tap-count changes update the accessible parent role")]
			public async Task TapCountChange_UpdatesParentAccessibilityRole()
			{
				SetupBuilder();

				var tap = new TapGestureRecognizer();
				var border = new Border
				{
					Content = new Label { Text = "Child action" },
					GestureRecognizers = { tap },
				};
				var layout = new VerticalStackLayout { Children = { border } };
				SemanticProperties.SetDescription(layout, "Actions");
				var page = new ContentPage { Content = layout };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)layout.Handler.PlatformView;
					Assert.False(platformView.IsAccessibilityElement);

					tap.NumberOfTapsRequired = 2;
					Assert.True(platformView.IsAccessibilityElement);

					tap.NumberOfTapsRequired = 1;
					Assert.False(platformView.IsAccessibilityElement);
				});
			}

			[Fact("Content replacement re-evaluates the semantic container role")]
			public async Task ContentReplacement_UpdatesParentAccessibilityRole()
			{
				SetupBuilder();

				var content = new Microsoft.Maui.Controls.ContentView { Content = new Button() };
				SemanticProperties.SetDescription(content, "Actions");
				SemanticProperties.SetHeadingLevel(content, SemanticHeadingLevel.Level2);
				var page = new ContentPage { Content = content };

				await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
				{
					await Task.Delay(100);

					var platformView = (MauiView)content.Handler.PlatformView;
					Assert.False(platformView.IsAccessibilityElement);
					Assert.False((platformView.AccessibilityTraits & UIAccessibilityTrait.Header)
						== UIAccessibilityTrait.Header);

					content.Content = new Label { Text = "Decorative content" };
					Assert.True(platformView.IsAccessibilityElement);
					Assert.True((platformView.AccessibilityTraits & UIAccessibilityTrait.Header)
						== UIAccessibilityTrait.Header);
				});
			}
		}
	}
}
