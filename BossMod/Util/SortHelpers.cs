namespace BossMod;

[SkipLocalsInit]
public static class SortHelpers
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortAOEsByActorID(List<Components.GenericAOEs.AOEInstance> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new AOEActorIDComparer());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortActorsByID(List<Actor> list) => RefSort.SortRefType(CollectionsMarshal.AsSpan(list), new ActorIDComparer());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortAOEsByActorIDDescending(List<Components.GenericAOEs.AOEInstance> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new ReverseComparer<AOEActorIDComparer, Components.GenericAOEs.AOEInstance>(new AOEActorIDComparer()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortActorsByIDDescending(List<Actor> list) => RefSort.SortRefType(CollectionsMarshal.AsSpan(list), new ReverseRefComparer<Actor>(new ActorIDComparer()));

    sealed class ActorIDComparer : IComparer<Actor>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(Actor? x, Actor? y) => x!.InstanceID.CompareTo(y!.InstanceID);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortAOEByActivation(List<Components.GenericAOEs.AOEInstance> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new AOEActivationComparer());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortEyesByActivation(List<Components.GenericGaze.Eye> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new EyeActivationComparer());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortForbiddenZonesByActivation(List<(ShapeDistance, DateTime, ulong)> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new ForbiddenZonesActivationComparer());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortForbiddenDirectionsByActivation(List<(Angle, Angle, DateTime)> list) => RefSort.Sort(CollectionsMarshal.AsSpan(list), new ForbiddenDirectionActivationComparer());

    private readonly struct AOEActorIDComparer : IRefComparer<Components.GenericAOEs.AOEInstance>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(ref Components.GenericAOEs.AOEInstance a, ref Components.GenericAOEs.AOEInstance b) => a.ActorID.CompareTo(b.ActorID);
    }

    private readonly struct AOEActivationComparer : IRefComparer<Components.GenericAOEs.AOEInstance>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(ref Components.GenericAOEs.AOEInstance a, ref Components.GenericAOEs.AOEInstance b) => a.Activation.CompareTo(b.Activation);
    }

    private readonly struct EyeActivationComparer : IRefComparer<Components.GenericGaze.Eye>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(ref Components.GenericGaze.Eye a, ref Components.GenericGaze.Eye b) => a.Activation.CompareTo(b.Activation);
    }

    private readonly struct ForbiddenZonesActivationComparer : IRefComparer<(ShapeDistance, DateTime, ulong)>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(ref (ShapeDistance, DateTime, ulong) a, ref (ShapeDistance, DateTime, ulong) b) => a.Item2.CompareTo(b.Item2);
    }

    private readonly struct ForbiddenDirectionActivationComparer : IRefComparer<(Angle, Angle, DateTime)>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(ref (Angle, Angle, DateTime) a, ref (Angle, Angle, DateTime) b) => a.Item3.CompareTo(b.Item3);
    }
}

[SkipLocalsInit]
public interface IRefComparer<T>
{
    int Compare(ref T a, ref T b);
}

[SkipLocalsInit]
public readonly struct ReverseComparer<TComparer, T>(TComparer comparer) : IRefComparer<T> where TComparer : struct, IRefComparer<T>
{
    private readonly TComparer _comparer = comparer;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(ref T a, ref T b) => -_comparer.Compare(ref a, ref b);
}

[SkipLocalsInit]
public sealed class ReverseRefComparer<T>(IComparer<T> comparer) : IComparer<T> where T : class
{
    private readonly IComparer<T> _comparer = comparer;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(T? x, T? y) => -_comparer.Compare(x!, y!);
}

[SkipLocalsInit]
public static class RefSort
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Sort<T, TComparer>(Span<T> span, TComparer comparer) where TComparer : struct, IRefComparer<T>
    {
        if (span.Length <= 1)
        {
            return;
        }
        IntroSort(span, 0, span.Length - 1, 2 * BitOperations.Log2((uint)span.Length), comparer);
    }

    private static void IntroSort<T, TComparer>(Span<T> span, int left, int right, int depthLimit, TComparer comparer) where TComparer : struct, IRefComparer<T>
    {
        while (left < right)
        {
            var size = right - left + 1;
            if (size <= 16)
            {
                InsertionSort(span, left, right, comparer);
                return;
            }

            if (depthLimit == 0)
            {
                HeapSort(span.Slice(left, size), comparer);
                return;
            }
            --depthLimit;

            var mid = left + ((right - left) >> 1);
            if (comparer.Compare(ref span[mid], ref span[left]) < 0)
            {
                Swap(ref span[mid], ref span[left]);
            }
            if (comparer.Compare(ref span[right], ref span[left]) < 0)
            {
                Swap(ref span[right], ref span[left]);
            }
            if (comparer.Compare(ref span[right], ref span[mid]) < 0)
            {
                Swap(ref span[right], ref span[mid]);
            }

            var pivot = span[mid];
            var lt = left;
            var i = left;
            var gt = right;
            while (i <= gt)
            {
                var cmp = comparer.Compare(ref span[i], ref pivot);
                if (cmp < 0)
                {
                    if (lt != i)
                    {
                        Swap(ref span[lt], ref span[i]);
                    }
                    ++lt;
                    ++i;
                }
                else if (cmp > 0)
                {
                    if (i != gt)
                    {
                        Swap(ref span[i], ref span[gt]);
                    }
                    --gt;
                }
                else
                {
                    ++i;
                }
            }

            if (lt - left < right - gt)
            {
                if (left < lt - 1)
                {
                    IntroSort(span, left, lt - 1, depthLimit, comparer);
                }
                left = gt + 1;
            }
            else
            {
                if (gt + 1 < right)
                {
                    IntroSort(span, gt + 1, right, depthLimit, comparer);
                }
                right = lt - 1;
            }
        }
    }

    private static void InsertionSort<T, TComparer>(Span<T> span, int left, int right, TComparer comparer) where TComparer : struct, IRefComparer<T>
    {
        for (var i = left + 1; i <= right; ++i)
        {
            var key = span[i];
            var j = i - 1;
            while (j >= left && comparer.Compare(ref span[j], ref key) > 0)
            {
                span[j + 1] = span[j];
                --j;
            }
            span[j + 1] = key;
        }
    }

    private static void HeapSort<T, TComparer>(Span<T> span, TComparer comparer) where TComparer : struct, IRefComparer<T>
    {
        var n = span.Length;
        for (var i = (n >> 1) - 1; i >= 0; --i)
        {
            SiftDown(span, i, n, comparer);
        }
        for (var i = n - 1; i > 0; --i)
        {
            Swap(ref span[0], ref span[i]);
            SiftDown(span, 0, i, comparer);
        }
    }

    private static void SiftDown<T, TComparer>(Span<T> span, int i, int n, TComparer comparer) where TComparer : struct, IRefComparer<T>
    {
        var val = span[i];
        while (true)
        {
            var child = (i << 1) + 1;
            if (child >= n)
            {
                break;
            }
            if (child + 1 < n && comparer.Compare(ref span[child + 1], ref span[child]) > 0)
            {
                ++child;
            }
            if (comparer.Compare(ref span[child], ref val) <= 0)
            {
                break;
            }
            span[i] = span[child];
            i = child;
        }
        span[i] = val;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Swap<T>(ref T a, ref T b) => (b, a) = (a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SortRefType<T>(Span<T> span, IComparer<T> comparer) where T : class => QuickSortRef(span, 0, span.Length - 1, comparer);

    private static void QuickSortRef<T>(Span<T> span, int left, int right, IComparer<T> comparer) where T : class
    {
        while (left < right)
        {
            var pivot = PartitionRef(span, left, right, comparer);
            if (pivot - left < right - pivot)
            {
                QuickSortRef(span, left, pivot - 1, comparer);
                left = pivot + 1;
            }
            else
            {
                QuickSortRef(span, pivot + 1, right, comparer);
                right = pivot - 1;
            }
        }
    }

    private static int PartitionRef<T>(Span<T> span, int left, int right, IComparer<T> comparer) where T : class
    {
        var pivot = span[right];
        var storeIndex = left;

        for (var i = left; i < right; ++i)
        {
            if (comparer.Compare(span[i], pivot) < 0)
            {
                if (storeIndex != i)
                {
                    Swap(ref span[storeIndex], ref span[i]);
                }
                ++storeIndex;
            }
        }

        Swap(ref span[storeIndex], ref span[right]);
        return storeIndex;
    }
}
