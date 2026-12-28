using System;
using System.Collections.Generic;
using BattleTech;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Scoped suppression for the exact confirmation VO queue created during rally-point move/jump sequence setup
    /// so multi-unit rally turns never pile up AudioEventManager.voQueues behind attacks or jumps.
    /// </summary>
    internal static class RallyVoGuard
    {
        private sealed class Scope
        {
            public string ExpectedQueueId;
            public bool SuppressedCreated;
            public AkCallbackManager.EventCallback PendingCallback;
        }

        private static readonly Stack<Scope> Scopes = new Stack<Scope>();

        internal static bool IsActive => Scopes.Count > 0;

        internal static void BeginScope(string expectedQueueId)
        {
            Scopes.Push(new Scope { ExpectedQueueId = expectedQueueId });
        }

        internal static void EndScope(bool invokePendingCallback)
        {
            if (Scopes.Count == 0) return;
            Scope scope = Scopes.Pop();
            if (invokePendingCallback)
            {
                InvokeAndClear(ref scope.PendingCallback);
            }
            else
            {
                scope.PendingCallback = null;
            }
        }

        internal static bool TrySuppressCreate(
            string id,
            MessageCenterMessage queueCompleteMessage,
            AkCallbackManager.EventCallback queueCompleteCallback)
        {
            if (Scopes.Count == 0 || queueCompleteMessage != null || string.IsNullOrEmpty(id)) return false;
            Scope top = Scopes.Peek();
            if (!string.Equals(id, top.ExpectedQueueId, StringComparison.Ordinal)) return false;

            InvokeAndClear(ref top.PendingCallback);
            top.SuppressedCreated = true;
            top.PendingCallback = queueCompleteCallback;
            return true;
        }

        internal static bool IsQueueSuppressed(string queueId)
        {
            if (Scopes.Count == 0 || string.IsNullOrEmpty(queueId)) return false;
            Scope top = Scopes.Peek();
            return top.SuppressedCreated && string.Equals(queueId, top.ExpectedQueueId, StringComparison.Ordinal);
        }

        internal static bool TryConsumeSuppressedStart(out AkCallbackManager.EventCallback pendingCallback)
        {
            pendingCallback = null;
            if (Scopes.Count == 0) return false;
            Scope top = Scopes.Peek();
            if (!top.SuppressedCreated) return false;

            pendingCallback = top.PendingCallback;
            top.PendingCallback = null;
            top.SuppressedCreated = false;
            return true;
        }

        internal static void Clear()
        {
            Scopes.Clear();
        }

        private static void InvokeAndClear(ref AkCallbackManager.EventCallback callback)
        {
            if (callback == null) return;
            AkCallbackManager.EventCallback cb = callback;
            callback = null;
            cb(null, AkCallbackType.AK_EndOfEvent, null);
        }
    }
}
