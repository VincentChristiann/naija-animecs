using System;
using Godot;

namespace Naija.Client
{
    public abstract partial class Page : Control
    {
        protected App app => App.I;
        /// <param name="top">safe-area inset at the top (layout units)</param>
        /// <param name="bottom">safe-area inset at the bottom</param>
        public abstract void Build(float top, float bottom);
        /// <summary>A fresh copy of this page (used when the window is resized).</summary>
        public virtual Page Clone() => (Page)Activator.CreateInstance(GetType());
    }
}
