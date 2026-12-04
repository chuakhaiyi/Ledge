// The dock in the hero: hover shows it on a mouse; a tap or Enter on the strip keeps it open.
document.querySelectorAll('[data-edge]').forEach((edge) => {
  const strip = edge.querySelector('.edge__strip');
  strip.addEventListener('click', () => {
    const open = edge.classList.toggle('is-open');
    strip.setAttribute('aria-expanded', String(open));
  });
  // A tap anywhere else puts the notes away again.
  document.addEventListener('click', (e) => {
    if (edge.contains(e.target)) return;
    edge.classList.remove('is-open');
    strip.setAttribute('aria-expanded', 'false');
  });
});

// The map's numbered pins appear once, when the diagram scrolls into view.
const io = new IntersectionObserver((entries) => entries.forEach((e) => {
  if (e.isIntersecting) { e.target.classList.add('is-in'); io.unobserve(e.target); }
}), { rootMargin: '0px 0px -15% 0px' });
document.querySelectorAll('.map').forEach((el) => io.observe(el));

// The look switcher: tabs with arrow keys. Without script every look shows in order.
document.querySelectorAll('[data-switch]').forEach((root) => {
  const tabs = [...root.querySelectorAll('[role="tab"]')];
  const select = (tab) => {
    tabs.forEach((t) => {
      const on = t === tab;
      t.setAttribute('aria-selected', String(on));
      t.tabIndex = on ? 0 : -1;
      document.getElementById(t.getAttribute('aria-controls')).hidden = !on;
    });
  };
  tabs.forEach((tab, i) => {
    tab.addEventListener('click', () => select(tab));
    tab.addEventListener('keydown', (e) => {
      const step = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
      if (!step) return;
      e.preventDefault();
      const next = tabs[(i + step + tabs.length) % tabs.length];
      select(next);
      next.focus();
    });
  });
});
