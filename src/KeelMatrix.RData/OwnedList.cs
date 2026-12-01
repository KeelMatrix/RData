using System.Collections;

namespace KeelMatrix.RData;

// Only the decoder owns the array. The public view exposes indexed and enumerated reads.
internal sealed class OwnedList<T>(T[] items) : IReadOnlyList<T>
{
    public T this[int index] => items[index];
    public int Count => items.Length;
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
