const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

for (const header of document.querySelectorAll("[data-menu]")) {
    const button = header.querySelector("[data-menu-toggle]");
    const navigation = document.getElementById(button.getAttribute("aria-controls"));
    const compact = window.matchMedia("(max-width: 760px)");

    function setMenu(open) {
        button.setAttribute("aria-expanded", String(open));
        button.setAttribute("aria-label", open ? "Закрыть меню" : "Открыть меню");
        button.querySelector("[data-menu-open]").hidden = open;
        button.querySelector("[data-menu-close]").hidden = !open;
        navigation.hidden = compact.matches && !open;
        button.hidden = !compact.matches;
    }

    header.setAttribute("data-enhanced", "");
    setMenu(false);
    compact.addEventListener("change", () => setMenu(false));
    button.addEventListener("click", () => setMenu(button.getAttribute("aria-expanded") !== "true"));
    document.addEventListener("pointerdown", event => {
        if (compact.matches && !navigation.hidden && !header.contains(event.target)) setMenu(false);
    });
    header.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && compact.matches && !navigation.hidden) {
            setMenu(false);
            button.focus();
        }
    });
}

if ("IntersectionObserver" in window) {
    const observer = new IntersectionObserver((entries) => {
        for (const entry of entries) {
            if (!entry.isIntersecting) continue;
            const element = entry.target;
            observer.unobserve(element);
            if (!reducedMotion.matches) {
                element.animate(
                    [{ opacity: .58, transform: "translateY(14px)" }, { opacity: 1, transform: "translateY(0)" }],
                    { duration: 460, delay: Number(element.dataset.revealDelay || 0), easing: "cubic-bezier(.2,.65,.25,1)", fill: "backwards" }
                );
            }
        }
    }, { threshold: .12 });
    for (const element of document.querySelectorAll("[data-reveal]")) observer.observe(element);
    const plates = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (!entry.isIntersecting) continue;
            entry.target.classList.add("in-frame");
            plates.unobserve(entry.target);
        }
    }, { threshold: .12 });
    for (const photo of document.querySelectorAll("[data-photo-reveal]")) plates.observe(photo);
    for (const group of document.querySelectorAll("[data-stagger]")) {
        [...group.children].forEach((item, index) => {
            item.dataset.revealDelay = Math.min(index, 3) * 55;
            observer.observe(item);
        });
    }
}

// Load the next editorial photograph only when the visitor requests it.
for (const cover of document.querySelectorAll("[data-cover]")) {
    const controls = cover.querySelector("[data-cover-controls]");
    const frame = cover.querySelector(".cover-frame");
    const original = frame.querySelector("picture");
    const scenes = [
        { caption: "Архитектура", picture: original },
        { caption: "Интерьер", template: frame.querySelector("[data-cover-interior]") },
        {
            caption: "Гродно, 2007", template: frame.querySelector("[data-cover-grodno]"),
            credit: "Petro Vlasenko · CC BY-SA 3.0", source: "https://commons.wikimedia.org/wiki/File:Hrodna_center.jpg"
        }
    ];
    let active = 0;
    let requested = 0;
    let revision = 0;
    async function change(step) {
        requested = (requested + step + scenes.length) % scenes.length;
        const index = requested;
        const ticket = ++revision;
        if (index === active) return;
        const scene = scenes[index];
        const next = scene.picture ??= document.importNode(scene.template.content.firstElementChild, true);
        try { await next.querySelector("img").decode(); }
        catch { if (ticket === revision) requested = active; return; }
        if (ticket !== revision) return;
        const previous = frame.querySelector("picture");
        frame.append(next);
        previous.remove();
        if (!reducedMotion.matches) next.animate([
            { clipPath: step > 0 ? "inset(0 0 0 5%)" : "inset(0 5% 0 0)", opacity: .76 },
            { clipPath: "inset(0)", opacity: 1 }
        ], { duration: 420, easing: "cubic-bezier(.16,1,.3,1)" });
        active = index;
        controls.querySelector("[data-cover-count]").textContent = String(index + 1).padStart(2, "0") + " / 03";
        const caption = controls.querySelector("[data-cover-caption]");
        caption.textContent = scene.caption;
        cover.classList.toggle("cover-interior", scene.template?.hasAttribute("data-cover-interior") === true);
        cover.classList.toggle("cover-city", Boolean(scene.credit));
        if (scene.credit) {
            const credit = document.createElement("a");
            credit.href = scene.source;
            credit.title = "Архивная фотография, цветокоррекция и кадрирование";
            credit.className = "cover-credit";
            credit.textContent = scene.credit;
            caption.append(credit);
        }
    }
    controls.hidden = false;
    controls.querySelector("[data-cover-next]").addEventListener("click", () => change(1));
    controls.querySelector("[data-cover-previous]").addEventListener("click", () => change(-1));
}

function fadePhoto(image) {
    if (!reducedMotion.matches) image.animate([{ opacity: .65 }, { opacity: 1 }], { duration: 220, easing: "ease-out" });
}

function changePropertyPhoto(image, url) {
    const previousPath = new URL(image.src).pathname;
    const nextPath = new URL(url, document.baseURI).pathname;
    for (const candidate of image.parentElement.querySelectorAll("[srcset]")) {
        candidate.srcset = candidate.srcset.replaceAll(previousPath, nextPath);
    }
    image.src = url;
}

for (const element of document.querySelectorAll("[data-card-gallery]")) {
    const controls = element.querySelector("[data-card-controls]");
    if (!controls) continue;
    const keys = element.dataset.cardGallery.split(",");
    const image = element.querySelector("img");
    const count = controls.querySelector("[data-photo-count]");
    let active = 0;
    function move(step) {
        active = (active + step + keys.length) % keys.length;
        changePropertyPhoto(image, "/photos/" + keys[active]);
        count.textContent = (active + 1) + " / " + keys.length;
        fadePhoto(image);
    }
    controls.hidden = false;
    controls.querySelector("[data-previous]").addEventListener("click", () => move(-1));
    controls.querySelector("[data-next]").addEventListener("click", () => move(1));
}

function simpleClick(event) {
    return event.button === 0 && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey;
}

for (const element of document.querySelectorAll("[data-gallery]")) {
    const main = element.querySelector("[data-gallery-main]");
    const image = main.querySelector("img");
    const thumbs = [...element.querySelectorAll("[data-gallery-photo]")];
    const controls = element.querySelector("[data-gallery-controls]");
    const lightbox = element.querySelector("[data-lightbox]");
    const fullscreen = lightbox.querySelector("[data-lightbox-image]");
    const counts = [...element.querySelectorAll("[data-gallery-count]")];
    const baseAlt = image.alt;
    let active = Math.max(0, thumbs.findIndex(thumb => thumb.hasAttribute("aria-current")));
    let suppressClickUntil = 0;

    function revealThumb(thumb, behavior) {
        const strip = thumb.parentElement;
        const viewport = strip.getBoundingClientRect();
        const frame = thumb.getBoundingClientRect();
        const options = { behavior };
        if (frame.left < viewport.left || frame.right > viewport.right)
            options.left = strip.scrollLeft + frame.left - viewport.left - (strip.clientWidth - thumb.offsetWidth) / 2;
        if (frame.top < viewport.top || frame.bottom > viewport.bottom)
            options.top = strip.scrollTop + frame.top - viewport.top - (strip.clientHeight - thumb.offsetHeight) / 2;
        if ("top" in options || "left" in options) strip.scrollTo(options);
    }

    function select(index, scrollThumb = true) {
        active = (index + thumbs.length) % thumbs.length;
        const url = thumbs[active].href;
        changePropertyPhoto(image, url);
        image.alt = baseAlt + " — фото " + (active + 1);
        main.href = url;
        if (lightbox.open) {
            fullscreen.src = url;
            fullscreen.alt = image.alt;
            fadePhoto(fullscreen);
        } else {
            fadePhoto(image);
        }
        thumbs.forEach((thumb, i) => {
            if (i === active) thumb.setAttribute("aria-current", "true");
            else thumb.removeAttribute("aria-current");
        });
        if (scrollThumb) revealThumb(thumbs[active], reducedMotion.matches ? "instant" : "smooth");
        for (const count of counts) count.textContent = (active + 1) + " / " + thumbs.length;
    }

    if (controls) controls.hidden = false;
    if (active > 0) requestAnimationFrame(() => revealThumb(thumbs[active], "instant"));
    thumbs.forEach((thumb, index) => {
        thumb.addEventListener("click", (event) => {
            if (!simpleClick(event)) return;
            event.preventDefault();
            select(index, false);
        });
    });
    for (const button of element.querySelectorAll("[data-gallery-previous]")) {
        button.addEventListener("click", () => select(active - 1));
    }
    for (const button of element.querySelectorAll("[data-gallery-next]")) {
        button.addEventListener("click", () => select(active + 1));
    }
    main.addEventListener("click", (event) => {
        if (!simpleClick(event)) return;
        if (Date.now() < suppressClickUntil) {
            event.preventDefault();
            return;
        }
        if (typeof lightbox.showModal !== "function") return;
        event.preventDefault();
        fullscreen.src = thumbs[active].href;
        fullscreen.alt = image.alt;
        lightbox.showModal();
    });
    element.addEventListener("keydown", (event) => {
        if (thumbs.length < 2 || event.altKey || event.ctrlKey || event.metaKey) return;
        if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
            event.preventDefault();
            select(active + (event.key === "ArrowRight" ? 1 : -1));
        }
    });

    if (thumbs.length > 1) {
        for (const surface of [main, lightbox.querySelector(".lightbox-stage")]) {
            let start;
            surface.addEventListener("pointerdown", (event) => {
                if (event.pointerType === "touch" && !event.target.closest("button")) start = { x: event.clientX, y: event.clientY };
            });
            surface.addEventListener("pointercancel", () => { start = undefined; });
            surface.addEventListener("pointerup", (event) => {
                if (!start) return;
                const dx = event.clientX - start.x;
                const dy = event.clientY - start.y;
                start = undefined;
                if (Math.abs(dx) > 48 && Math.abs(dx) > Math.abs(dy) * 1.4) {
                    suppressClickUntil = Date.now() + 400;
                    select(active + (dx > 0 ? -1 : 1));
                }
            });
        }
    }
}

for (const form of document.querySelectorAll("[data-submit-state]")) {
    const button = form.querySelector("button[type=submit]");
    const text = button.querySelector("span");
    const label = text.textContent;
    form.addEventListener("submit", (event) => {
        if (button.disabled) {
            event.preventDefault();
            return;
        }
        form.setAttribute("aria-busy", "true");
        button.disabled = true;
        text.textContent = button.dataset.pendingLabel;
    });
    window.addEventListener("pageshow", () => {
        form.removeAttribute("aria-busy");
        button.disabled = false;
        text.textContent = label;
    });
}
