using System;
using System.Collections.Generic;

namespace SlimeCorralSpawn.Marketplace
{
    /// <summary>
    /// Puente entre los hilos de red y el hilo principal de Unity.
    ///
    /// Por qué hace falta: `HttpClient` responde en un hilo del pool, y desde ahí NO se puede tocar nada de Unity
    /// (crear texturas, instanciar objetos, dibujar). Bajo Il2Cpp, además, hacerlo suele terminar en crash y no
    /// en excepción. Así que el trabajo de red devuelve su resultado acá, y el mod lo consume en su Update, en
    /// el hilo correcto.
    ///
    /// El presupuesto por frame evita el otro extremo: si vuelven 20 miniaturas juntas, subirlas todas en el
    /// mismo frame produce un tirón. Se procesan de a poco.
    /// </summary>
    internal static class AsyncTaskQueue
    {
        private static readonly Queue<Action> _main = new Queue<Action>();
        private static readonly object _lock = new object();

        /// <summary>Encola trabajo para el hilo principal. Se puede llamar desde CUALQUIER hilo.</summary>
        public static void Post(Action work)
        {
            if (work == null) return;
            lock (_lock) _main.Enqueue(work);
        }

        public static int Pending { get { lock (_lock) return _main.Count; } }

        /// <summary>Lo llama el Update del mod. Procesa hasta `budgetMs` de trabajo y deja el resto para el
        /// próximo frame, así una tanda grande de respuestas nunca congela el juego.</summary>
        internal static void Pump(float budgetMs = 4f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                Action a;
                lock (_lock)
                {
                    if (_main.Count == 0) return;
                    a = _main.Dequeue();
                }
                try { a(); }
                catch (Exception ex) { ModEntry.LogErrorOnce("AsyncTaskQueue.Run", ex); }
                if (sw.Elapsed.TotalMilliseconds >= budgetMs) return;
            }
        }

        internal static void Clear() { lock (_lock) _main.Clear(); }
    }
}
