using XRL.UI.Framework;

namespace OccularMutation
{
    // The list that the focus is in, and what is chosen there.
    internal static class FocusedList
    {
        internal static ScrollContext<FrameworkDataElement, NavigationContext> Of(NavigationContext context)
        {
            for (; context != null; context = context.parentContext)
                if (context is ScrollContext<FrameworkDataElement, NavigationContext> list) return list;
            return null;
        }

        internal static FrameworkDataElement Chosen(NavigationContext context)
        {
            var list = Of(context);
            int index = list?.selectedPosition ?? -1;
            return index >= 0 && index < list.length ? list.data[index] : null;
        }
    }
}
