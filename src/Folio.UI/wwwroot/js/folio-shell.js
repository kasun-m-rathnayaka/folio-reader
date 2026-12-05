window.folioShell = {
    applyPreferences(preferences) {
        const root = document.documentElement;
        root.dataset.theme = preferences.darkMode ? 'dark' : 'light';
        this.motionPreference = preferences.motion || 'system';
        this.applyMotion();
        window.chrome?.webview?.postMessage({ kind: 'theme-changed', darkMode: !!preferences.darkMode });
        // The window scales itself (WebView2 zoom factor), so text, icons and covers stay in proportion and layout stays exact.
        window.chrome?.webview?.postMessage({ kind: 'ui-scale', scale: preferences.uiScale || 1 });
    },
    // SET-1: Full, Reduced or Off; "system" follows prefers-reduced-motion and keeps following it.
    applyMotion() {
        const query = matchMedia('(prefers-reduced-motion: reduce)');
        if (!this.motionQueryBound) { query.addEventListener('change', () => this.applyMotion()); this.motionQueryBound = true; }
        const level = this.motionPreference === 'system' || !this.motionPreference ? (query.matches ? 'reduced' : 'full') : this.motionPreference;
        document.documentElement.dataset.motion = level;
        return level;
    },
    focusElement(id) { document.getElementById(id)?.focus({ preventScroll: true }); },
    setSceneKeyTarget(reference) { this.sceneKeyTarget = reference; },
    get motion() { return document.documentElement.dataset.motion || 'full'; },
    // Library ↔ reader: a 150 ms crossfade where View Transitions exist; motion "off" switches instantly.
    async navigateWithFade(url) {
        const navigate = () => window.Blazor.navigateTo(url);
        if (!document.startViewTransition || this.motion === 'off') { navigate(); return; }
        const transition = document.startViewTransition(navigate);
        transition.ready.catch(() => {});
        transition.finished.catch(() => {});
        await transition.updateCallbackDone.catch(() => {});
    },
    async colorModule() { return this._color ??= await import(new URL('_content/Folio.UI/js/folio-color.mjs', document.baseURI).href); },
    async dominantColor(url) {
        if (!url) return null;
        try {
            const image = new Image(); image.crossOrigin = 'anonymous'; image.src = url;
            await image.decode();
            const canvas = document.createElement('canvas'); canvas.width = canvas.height = 48;
            const context = canvas.getContext('2d', { willReadFrequently: true });
            context.drawImage(image, 0, 0, 48, 48);
            return (await this.colorModule()).dominantColor(context.getImageData(0, 0, 48, 48).data);
        } catch { return null; }
    },
    // DET-1: tint the details page with the cover's colour while text keeps 4.5:1; otherwise keep the neutral surface.
    async applyBookTint(element, coverUrl) {
        if (!element?.style) return;
        const color = await this.colorModule();
        const style = getComputedStyle(document.documentElement);
        const read = name => style.getPropertyValue(name).trim();
        const background = read('--folio-bg'), text = read('--folio-text'), muted = read('--folio-text-muted');
        const dominant = await this.dominantColor(coverUrl);
        if (!dominant) { element.style.removeProperty('--folio-accent'); element.style.removeProperty('--folio-details-tint'); return; }
        element.style.setProperty('--folio-accent', color.readableAccent(dominant, background));
        const tint = color.detailsTint(dominant, background, [text, muted]);
        if (tint) element.style.setProperty('--folio-details-tint', tint); else element.style.removeProperty('--folio-details-tint');
    },
    observeGrid(helper) {
        this.disconnectGrid();
        const grid = document.getElementById('folio-library-grid');
        if (!grid) return;
        this.gridObserver = new ResizeObserver(entries => {
            const width = entries[0].contentRect.width;
            if (width > 0) helper.invokeMethodAsync('OnColumnsChanged', Math.max(1, Math.min(8, Math.floor((width + 20) / 170)))).catch(() => {});
        });
        this.gridObserver.observe(grid);
    },
    disconnectGrid() { this.gridObserver?.disconnect(); this.gridObserver = null; },
    // Dialogs are native <dialog> elements opened modally (focus trap, Esc, top layer). Focus returns to whatever had
    // it outside the dialog when the dialog goes away.
    showDialog(dialog, owner) {
        if (!dialog || dialog.open) return;
        dialog.addEventListener('cancel', event => { event.preventDefault(); owner?.invokeMethodAsync('OnDialogCancel').catch(() => {}); });
        (this.dialogFocus ??= []).push(this.lastFocus);
        const focused = dialog.contains(document.activeElement) ? document.activeElement : null;
        dialog.showModal();
        focused?.focus();
    },
    restoreDialogFocus() {
        const element = this.dialogFocus?.pop();
        // Runs while Blazor is still removing the dialog: wait a frame so the page underneath can take focus.
        requestAnimationFrame(() => {
            if (element?.isConnected && !document.querySelector('dialog[open]') && !document.activeElement?.closest('dialog')) element.focus({ preventScroll: true });
        });
    }
};
document.addEventListener('focusin', event => {
    if (event.target instanceof HTMLElement && !event.target.closest('dialog')) window.folioShell.lastFocus = event.target;
});

// Menus (Components/Menu.razor) are popovers: the browser handles Esc, outside clicks and returning focus. Here they
// are placed under their button, flipped above it near the bottom of the window, and get arrow-key navigation.
const menuButton = menu => document.querySelector(`[popovertarget="${menu.id}"]:not([popovertargetaction="hide"])`);
const menuItems = menu => [...menu.querySelectorAll('[role^="menuitem"]:not([disabled])')];
document.addEventListener('beforetoggle', event => {
    const menu = event.target;
    if (!(menu instanceof HTMLElement) || !menu.classList.contains('folio-menu') || event.newState !== 'open') return;
    const rect = menuButton(menu)?.getBoundingClientRect();
    if (!rect) return;
    menu.style.top = `${rect.bottom + 4}px`;
    if (menu.classList.contains('align-end')) { menu.style.left = 'auto'; menu.style.right = `${Math.max(8, innerWidth - rect.right)}px`; }
    else { menu.style.right = 'auto'; menu.style.left = `${Math.max(8, rect.left)}px`; }
}, true);
document.addEventListener('toggle', event => {
    const menu = event.target;
    if (!(menu instanceof HTMLElement) || !menu.classList.contains('folio-menu') || event.newState !== 'open') return;
    const rect = menuButton(menu)?.getBoundingClientRect(), box = menu.getBoundingClientRect();
    if (rect && box.bottom > innerHeight - 8 && rect.top - box.height - 4 > 8) menu.style.top = `${rect.top - box.height - 4}px`;
    if (box.right > innerWidth - 8) { menu.style.left = 'auto'; menu.style.right = '8px'; }
    (menuItems(menu).find(item => item.getAttribute('aria-checked') === 'true' || item.classList.contains('is-selected')) ?? menuItems(menu)[0])?.focus();
}, true);
document.addEventListener('keydown', event => {
    const menu = event.target instanceof Element ? event.target.closest('.folio-menu') : null;
    if (!menu || !['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
    const items = menuItems(menu);
    if (!items.length) return;
    event.preventDefault();
    const index = items.indexOf(document.activeElement);
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1
        : (index + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
    items[next].focus();
});
// Scene shortcuts (Enter, D, Space, Esc, arrows, 1–9, ?). Ignored while typing, inside dialogs and menus, in the reader,
// and for Enter/Space on a focused control so its own activation runs once.
window.addEventListener('keydown', event => {
    const target = window.folioShell.sceneKeyTarget;
    if (!target || event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || window.folioReader?.pdfDoc) return;
    const element = event.target instanceof Element ? event.target : null;
    if (element?.closest('input, textarea, select, [contenteditable="true"], dialog, [role="menu"], :popover-open')) return;
    const keys = ['Enter', 'Escape', 'd', 'D', ' ', 'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', '?', '1', '2', '3', '4', '5', '6', '7', '8', '9'];
    if (!keys.includes(event.key)) return;
    // Space on a book in the focus layer means Details (SPEC: interactions), not the button's own activation.
    const spaceDetails = event.key === ' ' && element?.closest('[data-space-details]');
    if (!spaceDetails && (event.key === 'Enter' || event.key === ' ') && element?.closest('button, a[href], [role="button"], summary')) return;
    if (event.key.startsWith('Arrow') && element?.closest('.folio-shelves-list, .folio-books-scroll') && !element.closest('button')) return;
    if (event.key === ' ' || event.key.startsWith('Arrow')) event.preventDefault();
    target.invokeMethodAsync('OnSceneKey', event.key, event.shiftKey).catch(() => {});
});
window.addEventListener('keydown', event => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && !window.folioReader?.pdfDoc) {
        const search = document.getElementById('folio-library-search');
        if (search) { event.preventDefault(); search.focus(); search.select(); }
    }
});

// Touchpad pinch and Ctrl+wheel never scale the window (the reader handles them for the page itself).
window.addEventListener('wheel', event => { if (event.ctrlKey) event.preventDefault(); }, { passive: false });
for (const name of ['gesturestart', 'gesturechange', 'gestureend']) document.addEventListener(name, event => event.preventDefault());

// File objects cross the WebView boundary through WebView2's typed additionalObjects API.
document.addEventListener('dragover', event => {
    if (!event.dataTransfer?.types.includes('Files')) return;
    event.preventDefault(); event.dataTransfer.dropEffect = 'copy'; document.body.classList.add('folio-drop-active');
});
document.addEventListener('dragleave', event => { if (!event.relatedTarget) document.body.classList.remove('folio-drop-active'); });
document.addEventListener('drop', async event => {
    if (!event.dataTransfer?.types.includes('Files')) return;
    event.preventDefault(); document.body.classList.remove('folio-drop-active');
    const items = Array.from(event.dataTransfer.items), files = Array.from(event.dataTransfer.files);
    try {
        const handles = await Promise.all(items.map(item => item.getAsFileSystemHandle?.()));
        window.chrome?.webview?.postMessageWithAdditionalObjects({kind:'import-drop'}, handles.every(Boolean) ? handles : files);
    } catch { window.chrome?.webview?.postMessageWithAdditionalObjects({kind:'import-drop'}, files); }
});
