(() => {
    const cards = [...document.querySelectorAll("[data-property-id]")];
    const motion = window.matchMedia("(prefers-reduced-motion: reduce)");

    function markPhoto(id) {
        for (const card of cards) {
            const image = card.querySelector("[data-property-photo]");
            if (image) image.style.viewTransitionName = card.dataset.propertyId === id ? "property-shot-" + id : "none";
        }
    }

    function objectId(url) {
        if (!url) return "";
        const path = new URL(url, location.href);
        if (path.origin !== location.origin) return "";
        return /^\/object\/(\d+)\/?$/i.exec(path.pathname)?.[1] || "";
    }

    for (const card of cards) {
        const gallery = card.querySelector("[data-card-gallery]");
        const controls = card.querySelector("[data-card-controls]");
        const image = card.querySelector("[data-property-photo]");
        const links = [...card.querySelectorAll("[data-object-link]")];
        if (!image) continue;
        if (controls) {
            const keys = gallery.dataset.cardGallery.split(",");
            controls.addEventListener("click", event => {
                if (!event.target.closest("button")) return;
                const currentKey = new URL(image.src).pathname.split("/").pop();
                const index = keys.indexOf(currentKey);
                for (const link of links) {
                    const url = new URL(link.href);
                    if (index > 0) url.searchParams.set("photo", String(index + 1));
                    else url.searchParams.delete("photo");
                    link.href = url.href;
                }
            });
        }
        for (const link of links) {
            link.addEventListener("click", () => {
                if (!motion.matches) markPhoto(card.dataset.propertyId);
            });
        }
    }

    if (cards.length) {
        // On history navigation the destination card can differ from the last focused link.
        window.addEventListener("pageswap", event => {
            if (event.viewTransition && !motion.matches) markPhoto(objectId(event.activation?.entry?.url));
        });
        window.addEventListener("pagereveal", event => {
            if (event.viewTransition && !motion.matches) markPhoto(objectId(window.navigation?.activation?.from?.url));
        });
    }

})();
