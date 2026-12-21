extern alias ManagedBlake3;

using System;
using System.Linq;
using ManagedHasher = ManagedBlake3::Blake3.Hasher;
using NUnit.Framework;

namespace Blake3.Tests;

public class HasherStateTests
{
    [TestCase(0)]
    [TestCase(64)]
    [TestCase(1024)]
    [TestCase(1025)]
    [TestCase(3073)]
    [TestCase(1000123)]
    public void ClonesContinueIndependentlyAfterParallelUpdates(int length)
    {
        var prefix = Enumerable.Range(0, length).Select(i => (byte)(i % 251)).ToArray();
        using var managed = ManagedHasher.New();
        using var native = Hasher.New();
        managed.UpdateWithJoin(prefix);
        native.UpdateWithJoin(prefix);
        Assert.That(managed.BytesProcessed, Is.EqualTo((ulong)length));
        Assert.That(native.BytesProcessed, Is.EqualTo(managed.BytesProcessed));

        using (var left = managed.Clone())
        using (var right = native.Clone())
        {
            Assert.That(left.Finalize().ToString(), Is.EqualTo(native.Finalize().ToString()));
            Assert.That(right.Finalize().ToString(), Is.EqualTo(managed.Finalize().ToString()));
            left.Update("left"u8);
            right.Update("right"u8);
            Assert.That(left.Finalize().ToString(), Is.EqualTo(Hasher.Hash([.. prefix, .. "left"u8]).ToString()));
            Assert.That(right.Finalize().ToString(), Is.EqualTo(ManagedHasher.Hash([.. prefix, .. "right"u8]).ToString()));
            Assert.That(left.BytesProcessed, Is.EqualTo((ulong)length + 4));
            Assert.That(right.BytesProcessed, Is.EqualTo((ulong)length + 5));
        }

        managed.Update<int>([1, 2]);
        native.Update<int>([1, 2]);
        Assert.That(managed.BytesProcessed, Is.EqualTo((ulong)length + 8));
        Assert.That(native.BytesProcessed, Is.EqualTo(managed.BytesProcessed));
        Assert.That(managed.Finalize().ToString(), Is.EqualTo(native.Finalize().ToString()));
        managed.Reset();
        native.Reset();
        Assert.That(managed.BytesProcessed, Is.Zero);
        Assert.That(native.BytesProcessed, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ClonesPreserveModeAndKeyAcrossResetAndSourceDisposal(bool keyed)
    {
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        const string context = "Blake3.NET test clone";
        var prefix = new byte[4097];
        var managed = keyed ? ManagedHasher.NewKeyed(key) : ManagedHasher.NewDeriveKey(context);
        var native = keyed ? Hasher.NewKeyed(key) : Hasher.NewDeriveKey(context);
        managed.Update(prefix);
        native.Update(prefix);
        var expected = native.Finalize().ToString();
        using var managedClone = managed.Clone();
        using var nativeClone = native.Clone();
        managed.Dispose();
        native.Dispose();

        Assert.That(managedClone.BytesProcessed, Is.EqualTo((ulong)prefix.Length));
        Assert.That(nativeClone.BytesProcessed, Is.EqualTo(managedClone.BytesProcessed));
        Assert.That(managedClone.Finalize().ToString(), Is.EqualTo(expected));
        Assert.That(nativeClone.Finalize().ToString(), Is.EqualTo(expected));
        managedClone.Reset();
        nativeClone.Reset();
        managedClone.Update(prefix);
        nativeClone.Update(prefix);
        Assert.That(managedClone.Finalize().ToString(), Is.EqualTo(expected));
        Assert.That(nativeClone.Finalize().ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void CloneAndCountRejectInvalidInstances()
    {
        var managed = ManagedHasher.New();
        var native = Hasher.New();
        managed.Dispose();
        native.Dispose();
        Assert.Throws<ObjectDisposedException>(() => managed.Clone());
        Assert.Throws<ObjectDisposedException>(() => _ = managed.BytesProcessed);
        Assert.Throws<NullReferenceException>(() => native.Clone());
        Assert.Throws<NullReferenceException>(() => _ = native.BytesProcessed);
        Assert.Throws<NullReferenceException>(() => default(Hasher).Clone());
        Assert.Throws<NullReferenceException>(() => _ = default(Hasher).BytesProcessed);
    }
}
