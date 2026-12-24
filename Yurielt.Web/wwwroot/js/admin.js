(() => {
    for (const zone of document.querySelectorAll('[data-filter-zone]')) {
        const control = zone.querySelector('[data-table-search]');
        const note = zone.querySelector('[data-filter-note]');
        if (!control || !note) continue;
        const input = control.querySelector('input');
        const clean = text => text.toLocaleLowerCase('ru').replace(/ё/g, 'е').trim();
        const rows = [...zone.querySelectorAll('[data-filter-row]')].map(row => [row, clean(row.textContent)]);
        function filter() {
            const query = clean(input.value);
            let visible = 0;
            for (const [row, content] of rows) {
                row.hidden = !content.includes(query);
                if (!row.hidden) visible++;
            }
            note.hidden = !query;
            note.textContent = query ? (visible ? 'Найдено записей: ' + visible : 'Совпадений нет. Измените поисковый запрос.') : '';
        }
        control.hidden = false;
        input.addEventListener('input', filter);
        filter();
    }

    for (const input of document.querySelectorAll('[data-file-preview]')) {
        const container = document.getElementById(input.dataset.filePreview);
        if (!container) continue;
        let previews = [];
        function clear() {
            previews.forEach(url => URL.revokeObjectURL(url));
            previews = [];
            container.replaceChildren();
        }
        input.addEventListener('change', () => {
            clear();
            for (const file of [...input.files].slice(0, 10)) {
                if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type)) continue;
                const src = URL.createObjectURL(file);
                previews.push(src);
                const image = new Image();
                image.src = src;
                image.alt = file.name;
                image.decoding = 'async';
                container.append(image);
            }
        });
    }
})();
