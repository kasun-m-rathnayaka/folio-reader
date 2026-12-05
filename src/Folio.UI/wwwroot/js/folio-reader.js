import { rotateRect, clampRect, resolvePageIndex } from './reader-geometry.mjs';
// PDF.js (≈ 450 KB) loads when the first book opens, not at start-up.
let pdfjs = null;
async function loadPdfJs() {
    if (pdfjs) return pdfjs;
    pdfjs = await import('../lib/pdfjs/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = new URL('../lib/pdfjs/pdf.worker.min.mjs', import.meta.url).href;
    return pdfjs;
}
// Bundled with the app (scripts/vendor-pdfjs.mjs): character maps, standard fonts, ICC profiles and image decoders, so
// PDFs that rely on them render correctly without any network request.
const pdfAsset = folder => new URL(`../lib/pdfjs/${folder}/`, import.meta.url).href;
const pdfAssets = () => ({ cMapUrl: pdfAsset('cmaps'), cMapPacked: true, standardFontDataUrl: pdfAsset('standard_fonts'), iccUrl: pdfAsset('iccs'), wasmUrl: pdfAsset('wasm'), useSystemFonts: false });

class FolioReaderEngine {
    constructor() {
        this.pages = []; this.pdfDoc = null; this.zoom = 1; this.rotation = 0; this.currentPageIndex = 0;
        this.layoutMode = 'continuous'; this.searchMatches = []; this.searchVersion = 0;
        this.currentSearchMatchIndex = -1; this.currentSearchQuery = ''; this.disposed = true;
        this.history = []; this.historyIndex = -1;
        this.live = new Set(); this.active = new Set(); this.pageText = new Map();
    }
    init(id, helper) {
        this.container = document.getElementById(id);
        if (!this.container) throw new Error('Reader viewport is unavailable.');
        this.dotNetHelper = helper; this.disposed = false;
        this.events = new AbortController();
        const options = { signal: this.events.signal };
        this.container.classList.add('folio-reader-container');
        this.container.addEventListener('scroll', () => this.handleScroll(), { ...options, passive: true });
        this.container.addEventListener('wheel', e => this.handleWheel(e), { ...options, passive: false });
        this.container.addEventListener('mouseup', () => requestAnimationFrame(() => this.handleTextSelection()), options);
        document.addEventListener('selectionchange', () => {
            clearTimeout(this.selectionTimer);
            this.selectionTimer = setTimeout(() => this.handleTextSelection(), 60);
        }, options);
        window.addEventListener('keydown', e => this.handleKeyDown(e), options);
        window.addEventListener('pointermove', e => {
            const reader = document.querySelector('.folio-zen-active');
            if (reader && e.clientY < 90) {
                reader.classList.add('folio-chrome-revealed'); clearTimeout(this.chromeTimer);
                this.chromeTimer = setTimeout(() => reader.classList.remove('folio-chrome-revealed'), 2000);
            }
        }, options);
        // Fit modes re-render on resize; wait until the window or sidebar stops moving.
        this.resizeObserver = new ResizeObserver(() => {
            if (!(this.zoom < 0 && this.pdfDoc)) return;
            clearTimeout(this.resizeTimer);
            this.resizeTimer = setTimeout(() => { if (!this.disposed) this.refreshLayout(); }, 150);
        });
        this.resizeObserver.observe(this.container);
    }
    async notify(method, payload) {
        if (this.disposed || !this.dotNetHelper) return;
        try { await this.dotNetHelper.invokeMethodAsync(method, ...(payload === undefined ? [] : [payload])); }
        catch (error) {
            console.error(`[FolioReader] ${method} failed`, error);
            window.chrome?.webview?.postMessage({kind:'reader-error',code:`interop:${method}`,detail:String(error.message || error)});
        }
    }
    async loadDocument(url, initialPage = 0, initialOffset = 0, initialZoom = 1, mode = 'continuous', password = null) {
        let timeout;
        try {
            this.container.replaceChildren();
            const pdfjs = await loadPdfJs();
            if (this.disposed) return;
            this.live.clear(); this.active.clear(); this.pageText.clear();
            this.loadingTask = pdfjs.getDocument({ url, password: password || undefined, isEvalSupported: false, disableAutoFetch: true, ...pdfAssets() });
            timeout = setTimeout(() => this.loadingTask?.destroy(), 30000);
            this.pdfDoc = await this.loadingTask.promise;
            clearTimeout(timeout);
            if (this.disposed) return;
            this.totalPages = this.pdfDoc.numPages;
            this.currentPageIndex = resolvePageIndex(initialPage, this.totalPages);
            this.zoom = initialZoom === -1 || initialZoom === -2 ? initialZoom : Math.max(.25, Math.min(4, initialZoom));
            this.layoutMode = mode; this.rotation = 0;
            const firstPage = await this.pdfDoc.getPage(this.currentPageIndex + 1);
            const viewport = firstPage.getViewport({ scale: 1 });
            const fragment = document.createDocumentFragment();
            this.pages = Array.from({ length: this.totalPages }, (_, index) => {
                const wrapper = document.createElement('div'); wrapper.inert = true;
                wrapper.className = 'folio-page-wrapper'; wrapper.dataset.pageIndex = index; wrapper.setAttribute('aria-label', `Page ${index + 1}`);
                const canvasWrap = document.createElement('div'); canvasWrap.className = 'folio-canvas-layer';
                const textLayer = document.createElement('div'); textLayer.className = 'folio-text-layer textLayer';
                const linkLayer = document.createElement('div'); linkLayer.className = 'folio-link-layer';
                const overlay = document.createElement('div'); overlay.className = 'folio-overlay-layer';
                const dogEar = document.createElement('button'); dogEar.className = 'folio-dog-ear'; dogEar.setAttribute('aria-label', `Bookmark page ${index + 1}`); dogEar.setAttribute('aria-pressed', 'false'); dogEar.innerHTML = '<span class="folio-dog-ear-triangle"></span>';
                dogEar.addEventListener('click', () => this.notify('OnDogEarToggled', index), { signal: this.events.signal });
                wrapper.append(canvasWrap, textLayer, linkLayer, overlay, dogEar); fragment.append(wrapper);
                return { index, container: wrapper, canvasWrap, textLayer, linkLayer, overlayLayer: overlay, dogEar,
                    width: viewport.width, height: viewport.height, proxy: index === this.currentPageIndex ? firstPage : null,
                    rendered: false, rendering: false, generation: 0, annotations: [] };
            });
            this.container.append(fragment);
            this.updateLayoutDisplay(); this.goToPage(this.currentPageIndex, initialOffset, false, false);
            await this.renderPage(this.pages[this.currentPageIndex]);
            if (this.disposed) return;
            await this.notify('OnDocumentLoaded', { totalPages: this.totalPages, outline: [] });
            this.scheduleVirtualization();
            this.pdfDoc.getOutline().then(async outline => {
                const resolved = await this.formatOutline(outline);
                await this.notify('OnOutlineLoaded', resolved);
            }).catch(() => {});
        } catch (error) {
            clearTimeout(timeout);
            if (this.disposed) return;
            await this.notify('OnReaderError', { code: error.name === 'PasswordException' ? 'password' : 'load', message: 'The document could not be opened.' });
            console.error('[FolioReader] Document loading failed', error);
        }
    }
    async destinationIndex(destination) {
        const dest = typeof destination === 'string' ? await this.pdfDoc.getDestination(destination) : destination;
        if (!Array.isArray(dest)) return 0;
        return resolvePageIndex(typeof dest[0] === 'number' ? dest[0] : await this.pdfDoc.getPageIndex(dest[0]), this.totalPages);
    }
    async formatOutline(outline) {
        return await Promise.all((outline || []).map(async node => ({ title: node.title || 'Untitled',
            pageIndex: await this.destinationIndex(node.dest).catch(() => 0), children: await this.formatOutline(node.items) })));
    }
    getEffectiveZoom() {
        if (this.zoom > 0) return this.zoom;
        const page = this.pages[this.currentPageIndex];
        if (!page) return 1;
        const sideways = this.rotation % 180 !== 0;
        const w = sideways ? page.height : page.width, h = sideways ? page.width : page.height;
        const scaleW = Math.max(1, this.container.clientWidth - 64) / w;
        const scaleH = Math.max(1, this.container.clientHeight - 48) / h;
        return Math.max(.25, Math.min(4, this.zoom === -2 ? Math.min(scaleW, scaleH) : scaleW));
    }
    updatePageDimensions() {
        const scale = this.getEffectiveZoom(), sideways = this.rotation % 180 !== 0;
        for (const page of this.pages) {
            page.container.style.width = `${(sideways ? page.height : page.width) * scale}px`;
            page.container.style.height = `${(sideways ? page.width : page.height) * scale}px`;
        }
    }
    updateLayoutDisplay() {
        for (const page of this.pages) page.container.style.display = this.layoutMode === 'single' && page.index !== this.currentPageIndex ? 'none' : 'block';
        this.updatePageDimensions();
    }
    currentOffset() {
        const page = this.pages[this.currentPageIndex];
        // A hidden or closing reader has zero-height pages: report the top of the page, never NaN.
        if (!page || !page.container.offsetHeight) return 0;
        const offset = (this.container.scrollTop - page.container.offsetTop) / page.container.offsetHeight;
        return Number.isFinite(offset) ? Math.max(0, Math.min(1, offset)) : 0;
    }
    // Scrolling does its work at most once per frame.
    handleScroll() {
        if (this.disposed || !this.pages.length || this.scrollFrame) return;
        this.scrollFrame = requestAnimationFrame(() => {
            this.scrollFrame = 0;
            if (this.disposed || !this.pages.length) return;
            if (this.layoutMode !== 'single') this.currentPageIndex = this.pageAt(this.container.scrollTop + Math.min(120, this.container.clientHeight / 4));
            // Throttle rather than debounce: uninterrupted scrolling still reports progress.
            if (!this.positionTimer) this.positionTimer = setTimeout(() => { this.positionTimer = null; this.emitPosition(); }, 500);
            this.scheduleVirtualization();
        });
    }
    /** The last page whose top is at or above y (pages are laid out in order, so a binary search suffices). */
    pageAt(y) {
        let low = 0, high = this.pages.length - 1, found = 0;
        while (low <= high) {
            const mid = (low + high) >> 1;
            if (this.pages[mid].container.offsetTop <= y) { found = mid; low = mid + 1; } else high = mid - 1;
        }
        return found;
    }
    async emitPosition() {
        if (this.positionBusy) { this.positionPending = true; return; }
        this.positionBusy = true;
        try {
            do {
                this.positionPending = false;
                await this.notify('OnPositionChanged', { pageIndex: this.currentPageIndex, offsetPercent: this.currentOffset(), zoom: this.zoom });
            } while (this.positionPending && !this.disposed);
        } finally { this.positionBusy = false; }
    }
    /** Renders the visible pages plus one on each side; recycles the rest. Only pages whose state changes are touched. */
    scheduleVirtualization() {
        if (this.disposed || !this.pages.length) return;
        let start = this.currentPageIndex, end = this.currentPageIndex;
        if (this.layoutMode !== 'single') {
            const top = this.container.scrollTop, bottom = top + this.container.clientHeight;
            start = Math.max(0, Math.min(this.currentPageIndex, this.pageAt(top)) - 1);
            end = Math.min(this.pages.length - 1, Math.max(this.currentPageIndex, this.pageAt(bottom)) + 1);
        }
        const next = new Set();
        for (let i = start; i <= end; i++) next.add(i);
        for (const index of this.active) if (!next.has(index)) this.pages[index].container.inert = true;
        for (const index of this.live) if (!next.has(index)) this.recyclePage(this.pages[index]);
        for (const index of next) {
            const page = this.pages[index];
            page.container.inert = false;
            if (!page.rendered && !page.rendering) this.renderPage(page);
        }
        this.active = next;
    }
    async renderPage(page) {
        if (!page || page.rendering || this.disposed) return;
        page.rendering = true; this.live.add(page.index);
        const generation = ++page.generation;
        try {
            page.proxy ||= await this.pdfDoc.getPage(page.index + 1);
            if (generation !== page.generation || this.disposed) return;
            const base = page.proxy.getViewport({ scale: 1 });
            if (page.width !== base.width || page.height !== base.height) {
                const offset = this.currentOffset(); page.width = base.width; page.height = base.height; this.updatePageDimensions();
                this.goToPage(this.currentPageIndex, offset, false);
            }
            const viewport = page.proxy.getViewport({ scale: this.getEffectiveZoom(), rotation: (page.proxy.rotate + this.rotation) % 360 });
            page.viewport = viewport;
            const canvas = document.createElement('canvas');
            const dpr = Math.min(window.devicePixelRatio || 1, 2);
            canvas.width = Math.ceil(viewport.width * dpr); canvas.height = Math.ceil(viewport.height * dpr);
            canvas.style.width = `${viewport.width}px`; canvas.style.height = `${viewport.height}px`;
            page.canvasWrap.replaceChildren(canvas);
            page.canvasWrap.style.filter = this.theme?.cssFilter || 'none';
            page.renderTask = page.proxy.render({ canvasContext: canvas.getContext('2d'), viewport,
                transform: dpr !== 1 ? [dpr, 0, 0, dpr, 0, 0] : null });
            await page.renderTask.promise;
            if (generation !== page.generation || this.disposed) return;
            page.textLayer.replaceChildren();
            page.container.style.setProperty('--scale-factor', viewport.scale);
            page.container.style.setProperty('--total-scale-factor', viewport.scale);
            page.textTask = new pdfjs.TextLayer({ textContentSource: await page.proxy.getTextContent(), container: page.textLayer, viewport });
            await page.textTask.render();
            if (generation !== page.generation || this.disposed) return;
            await this.renderLinks(page, viewport);
            page.rendered = true;
            this.drawAnnotations(page.index, page.annotations);
            this.markSearch(page);
            await this.notify('OnPageRendered', page.index);
        } catch (error) {
            if (generation === page.generation && !this.disposed && error.name !== 'RenderingCancelledException' && error.name !== 'AbortException') {
                console.error(`[FolioReader] Page ${page.index + 1} failed`, error);
                window.chrome?.webview?.postMessage({kind:'reader-error',code:error.name,detail:error.message});
                if (!page.canvasWrap.querySelector('canvas')) page.canvasWrap.textContent = 'This page could not be displayed. Try another page or reopen the book.';
            }
        } finally {
            if (generation === page.generation) { page.rendering = false; page.renderTask = null; page.textTask = null; }
        }
    }
    async renderLinks(page, viewport) {
        page.linkLayer.replaceChildren();
        for (const annotation of await page.proxy.getAnnotations({ intent: 'display' })) {
            if (annotation.subtype !== 'Link' || (!annotation.url && !annotation.dest)) continue;
            const [x0,y0,x1,y1] = annotation.rect;
            const box = [...viewport.convertToViewportPoint(x0,y0), ...viewport.convertToViewportPoint(x1,y1)];
            const link = document.createElement('button'); link.className = 'folio-pdf-link';
            link.style.left = `${Math.min(box[0], box[2])}px`; link.style.top = `${Math.min(box[1], box[3])}px`;
            link.style.width = `${Math.abs(box[2] - box[0])}px`; link.style.height = `${Math.abs(box[3] - box[1])}px`;
            link.setAttribute('aria-label', annotation.url ? `Open external link: ${annotation.url}` : 'Follow reference in this book');
            link.title = annotation.url || 'Go to reference';
            link.addEventListener('click', async () => {
                if (annotation.url) await this.notify('OnExternalLinkRequested', annotation.url);
                else { this.history.splice(this.historyIndex + 1); this.history.push({ page: this.currentPageIndex, offset: this.currentOffset() }); this.historyIndex = this.history.length - 1; this.goToPage(await this.destinationIndex(annotation.dest)); }
            }, { signal: this.events.signal });
            page.linkLayer.append(link);
        }
    }
    recyclePage(page) {
        page.generation++; page.renderTask?.cancel(); page.textTask?.cancel();
        page.canvasWrap.querySelectorAll('canvas').forEach(c => { c.width = 0; c.height = 0; });
        page.canvasWrap.replaceChildren(); page.textLayer.replaceChildren(); page.linkLayer.replaceChildren();
        page.rendered = false; page.rendering = false; page.renderTask = null; page.textTask = null;
        this.live.delete(page.index);
    }
    goToPage(index, offset = 0, report = true, schedule = true) {
        if (!this.pages.length) return;
        this.currentPageIndex = resolvePageIndex(index, this.pages.length);
        if (this.layoutMode === 'single') this.updateLayoutDisplay();
        const page = this.pages[this.currentPageIndex];
        // At the top of a page, leave a little of the gap above it showing so the page edge does not touch the toolbar.
        const within = page.container.offsetHeight * Math.max(0, Math.min(1, offset));
        this.container.scrollTop = page.container.offsetTop + (within > 0 ? within : -16);
        if (schedule) this.scheduleVirtualization(); if (report) this.emitPosition();
    }
    refreshLayout() {
        const index = this.currentPageIndex, offset = this.currentOffset();
        for (const live of [...this.live]) this.recyclePage(this.pages[live]);
        this.updateLayoutDisplay(); this.goToPage(index, offset);
    }
    setZoom(zoom) { this.zoom = zoom; this.refreshLayout(); }
    /** Touchpad pinch arrives as Ctrl+wheel: it zooms the page, never the whole window. */
    handleWheel(e) {
        if (!e.ctrlKey) return;
        e.preventDefault();
        if (!this.pdfDoc || this.disposed) return;
        // A touchpad reports small deltas; a mouse wheel reports about 100 per notch, so give it a fixed step.
        const step = Math.abs(e.deltaY) >= 50 ? Math.sign(-e.deltaY) * .15 : -e.deltaY * .01;
        this.pinchTarget = Math.max(.25, Math.min(4, (this.pinchTarget ?? this.getEffectiveZoom()) * Math.exp(step)));
        if (this.pinchFrame) return;
        this.pinchFrame = requestAnimationFrame(() => {
            this.pinchFrame = 0;
            if (this.disposed) return;
            this.setZoom(this.pinchTarget);
            clearTimeout(this.pinchTimer);
            this.pinchTimer = setTimeout(() => { this.pinchTarget = null; this.emitPosition(); }, 150);
        });
    }
    setFitWidth() { this.setZoom(-1); }
    setFitPage() { this.setZoom(-2); }
    setLayoutMode(mode) { this.layoutMode = mode; this.refreshLayout(); }
    setRotation(degrees) { this.rotation = ((this.rotation + degrees) % 360 + 360) % 360; this.refreshLayout(); }
    handleTextSelection() {
        const selection = window.getSelection();
        if (!selection || selection.isCollapsed || !selection.rangeCount) return;
        const range = selection.getRangeAt(0);
        const closestPage = node => (node?.nodeType === 1 ? node : node?.parentElement)?.closest('.folio-page-wrapper');
        const node = closestPage(range.startContainer), end = closestPage(range.endContainer);
        if (!node) return;
        if (node !== end) { this.notify('OnSelectionUnavailable'); return; }
        const pageRect = node.getBoundingClientRect();
        const rects = Array.from(range.getClientRects()).filter(r => r.width > 1 && r.height > 1)
            .map(r => rotateRect(clampRect({ x: (r.left - pageRect.left) / pageRect.width, y: (r.top - pageRect.top) / pageRect.height, width: r.width / pageRect.width, height: r.height / pageRect.height }), -this.rotation));
        const text = selection.toString().trim();
        if (text && rects.length) {
            const bounds = range.getBoundingClientRect();
            this.notify('OnTextSelected', { pageIndex: Number(node.dataset.pageIndex), selectedText: text, rects,
                clientX: Math.max(12, Math.min(window.innerWidth - 360, bounds.left)), clientY: Math.max(70, bounds.top - 52) });
        }
    }
    clearSelectionBox() { window.getSelection()?.removeAllRanges(); }
    drawAnnotations(index, annotations) {
        const page = this.pages[index]; if (!page) return;
        page.annotations = annotations || [];
        page.overlayLayer.querySelectorAll('.folio-annotation-item').forEach(el => el.remove());
        for (const annotation of page.annotations) for (const original of annotation.rects || []) {
            const r = rotateRect(original, this.rotation), el = document.createElement('div');
            el.className = `folio-annotation-item folio-annotation-${(annotation.type || 'Highlight').toLowerCase()}`;
            el.dataset.annotationId = annotation.id;
            Object.assign(el.style, { left: `${r.x * 100}%`, top: `${r.y * 100}%`, width: `${r.width * 100}%`, height: `${r.height * 100}%` });
            if (annotation.type === 'Underline') {
                const edge = {0:'borderBottom',90:'borderLeft',180:'borderTop',270:'borderRight'}[this.rotation];
                el.style[edge] = `2px solid ${annotation.colorHex}`;
            }
            else if (annotation.type === 'Strike') { el.style.background = `linear-gradient(${this.rotation % 180 ? 'to right' : 'to bottom'}, transparent 45%, ${annotation.colorHex} 45%, ${annotation.colorHex} 55%, transparent 55%)`; }
            else { el.style.backgroundColor = annotation.colorHex; el.style.opacity = '.3'; }
            el.addEventListener('dblclick', () => this.notify('OnAnnotationClicked', annotation.id), { signal: this.events.signal });
            page.overlayLayer.append(el);
        }
    }
    pulseAnnotation(id) { document.querySelectorAll(`[data-annotation-id="${id}"]`).forEach(el => { el.classList.add('folio-annotation-pulsing'); setTimeout(() => el.classList.remove('folio-annotation-pulsing'), 1000); }); }
    setDogEar(index, folded) { const ear = this.pages[index]?.dogEar; ear?.classList.toggle('active', folded); ear?.setAttribute('aria-pressed', folded ? 'true' : 'false'); }
    async getPageText(index) {
        if (!this.pdfDoc) return null;
        const page = await this.pdfDoc.getPage(index + 1), content = await page.getTextContent();
        return { text: content.items.map(i => i.str || '').join(' '), items: [] };
    }
    // Side-panel previews draw straight into the panel's canvas: no PNG encoding and no data URL through .NET. The
    // panel recycles canvases while scrolling, so a newer request for the same canvas cancels the older one.
    async drawThumbnail(canvas, index) {
        if (!this.pdfDoc || this.disposed || !canvas?.getContext) return false;
        this.thumbnailTasks ??= new WeakMap();
        this.thumbnailTasks.get(canvas)?.cancel();
        const request = {}; this.thumbnailTasks.set(canvas, { cancel() { request.cancelled = true; } });
        const page = await this.pdfDoc.getPage(index + 1);
        if (this.disposed || request.cancelled) return false;
        const base = page.getViewport({ scale: 1, rotation: this.rotation });
        const fit = Math.min(110 / base.width, 146 / base.height), ratio = Math.min(2, window.devicePixelRatio || 1);
        const viewport = page.getViewport({ scale: fit * ratio, rotation: this.rotation });
        canvas.width = Math.ceil(viewport.width); canvas.height = Math.ceil(viewport.height);
        canvas.style.width = `${Math.round(base.width * fit)}px`; canvas.style.height = `${Math.round(base.height * fit)}px`;
        const task = page.render({ canvasContext: canvas.getContext('2d'), viewport });
        this.thumbnailTasks.set(canvas, task);
        try { await task.promise; return true; }
        catch (error) { if (error?.name === 'RenderingCancelledException') return false; throw error; }
        finally { if (this.thumbnailTasks.get(canvas) === task) this.thumbnailTasks.delete(canvas); }
    }
    async search(query, forward = true) {
        if (!this.pdfDoc || !query.trim()) return;
        const normalized = query.trim().toLowerCase();
        if (normalized !== this.currentSearchQuery) {
            this.currentSearchQuery = normalized; this.currentSearchMatchIndex = -1; this.searchMatches = [];
            const version = ++this.searchVersion;
            for (let index = 0; index < this.totalPages; index++) {
                // Page text is read once per document; later queries only scan the cached strings.
                let text = this.pageText.get(index);
                if (text === undefined) {
                    const proxy = await this.pdfDoc.getPage(index + 1), content = await proxy.getTextContent();
                    text = content.items.map(i => i.str || '').join(' ').toLowerCase();
                    this.pageText.set(index, text);
                }
                if (version !== this.searchVersion || this.disposed) return;
                let position = text.indexOf(normalized);
                while (position !== -1) { this.searchMatches.push({ pageIndex:index, charIndex:position }); position = text.indexOf(normalized, position + normalized.length); }
                if (index === this.currentPageIndex) this.markSearch(this.pages[index]);
                if (index % 32 === 0) await new Promise(resolve => setTimeout(resolve, 0));
            }
        }
        const total = this.searchMatches.length;
        if (total) {
            this.currentSearchMatchIndex = (this.currentSearchMatchIndex + (forward ? 1 : -1) + total) % total;
            this.goToPage(this.searchMatches[this.currentSearchMatchIndex].pageIndex);
        }
        this.pages.filter(p => p.rendered).forEach(p => this.markSearch(p));
        await this.notify('OnSearchMatch', { currentMatch:total ? this.currentSearchMatchIndex + 1 : 0, totalMatches:total, pageIndex:this.currentPageIndex });
    }
    markSearch(page) { if (!page) return; for (const span of page.textLayer.querySelectorAll('span')) span.classList.toggle('folio-search-hit', !!this.currentSearchQuery && span.textContent.toLowerCase().includes(this.currentSearchQuery)); }
    clearSearch() { this.searchVersion++; this.currentSearchQuery = ''; this.searchMatches = []; this.currentSearchMatchIndex = -1; this.pages.forEach(p => this.markSearch(p)); }
    handleKeyDown(e) {
        if (e.target.closest('input,textarea,select,[contenteditable="true"],dialog,[role="menu"]') || this.disposed) return;
        const ctrl = e.ctrlKey || e.metaKey, key = e.key.toLowerCase();
        if ((ctrl && ['g','d','f','k','+','=','-'].includes(key)) || ['F11','Escape'].includes(e.key) || (!ctrl && ['h'].includes(key) && window.getSelection()?.toString().trim())) {
            e.preventDefault(); this.notify('OnReaderShortcut', { key:e.key, ctrlKey:ctrl, altKey:e.altKey }); return;
        }
        if (e.altKey && e.key === 'ArrowLeft' && this.historyIndex >= 0) {
            e.preventDefault(); const current = { page:this.currentPageIndex, offset:this.currentOffset() };
            const target = this.history[this.historyIndex]; this.history[this.historyIndex--] = current; this.goToPage(target.page, target.offset); return;
        }
        if (e.altKey && e.key === 'ArrowRight' && this.historyIndex + 1 < this.history.length) {
            e.preventDefault(); const current = { page:this.currentPageIndex, offset:this.currentOffset() };
            const target = this.history[++this.historyIndex]; this.history[this.historyIndex] = current; this.goToPage(target.page,target.offset); return;
        }
        const deltas = { ArrowRight:1, PageDown:1, ArrowLeft:-1, PageUp:-1 };
        if (e.key in deltas) { e.preventDefault(); this.goToPage(this.currentPageIndex + deltas[e.key]); }
        else if (e.key === 'Home' || e.key === 'End') { e.preventDefault(); this.goToPage(e.key === 'Home' ? 0 : this.totalPages - 1); }
    }
    applyTheme(theme) { this.theme = theme; this.pages.forEach(p => p.canvasWrap.style.filter = theme.cssFilter || 'none'); }
    async dispose() {
        this.disposed = true; this.searchVersion++; clearTimeout(this.positionTimer); clearTimeout(this.resizeTimer); cancelAnimationFrame(this.scrollFrame); this.scrollFrame = 0; clearTimeout(this.chromeTimer); clearTimeout(this.selectionTimer); clearTimeout(this.pinchTimer); cancelAnimationFrame(this.pinchFrame); this.pinchFrame = 0; this.pinchTarget = null; this.events?.abort(); this.resizeObserver?.disconnect();
        for (const live of [...this.live]) this.recyclePage(this.pages[live]);
        this.pages = []; this.live.clear(); this.active.clear(); this.pageText.clear(); this.dotNetHelper = null;
        await this.loadingTask?.destroy(); this.pdfDoc = null; this.loadingTask = null;
        this.container?.replaceChildren();
    }
}
const methods = ['loadDocument','goToPage','setZoom','setFitWidth','setFitPage','setLayoutMode','setRotation','search','clearSearch','getPageText','drawThumbnail','drawAnnotations','pulseAnnotation','setDogEar','clearSelectionBox','applyTheme'];
window.folioReader = {
    engine: null,
    get pdfDoc() { return this.engine?.pdfDoc; },
    init(id, helper) { this.engine = new FolioReaderEngine(); this.engine.init(id, helper); },
    async dispose() { await this.engine?.dispose(); this.engine = null; }
};
for (const method of methods) window.folioReader[method] = (...args) => window.folioReader.engine?.[method](...args);
