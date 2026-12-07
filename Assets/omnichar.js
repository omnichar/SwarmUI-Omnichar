// Omnichar Characters tab for SwarmUI: build a .char from reference images and pick it for generation.


class OmnicharCreator {
    static MAX_PER_ROLE = 3;
    static MAX_BYTES = 12 * 1024 * 1024;
    static TYPES = ['image/png', 'image/jpeg', 'image/webp'];

    constructor() {
        this.files = { face: [], body: [], cloth: [] };
        this.busy = false;
        this.listed = false;
        this.builderReady = false;
        setInterval(() => this.tick(), 2000);
    }

    el(id) {
        return document.getElementById(id);
    }

    make(tag, text, cls) {
        let node = document.createElement(tag);
        if (text != null) {
            node.textContent = text;
        }
        if (cls) {
            node.className = cls;
        }
        return node;
    }

    tick() {
        let pane = this.el('omnicharcharacters');
        let visible = pane && pane.classList.contains('active');
        if (visible && !this.listed) {
            this.refreshList();
            this.checkBuilder();
        }
        this.listed = visible;
    }

    // The builder is omnichar-sdk, a small pure-Python package; generating with a character needs none of it.
    checkBuilder() {
        genericRequest('OmnicharBuilderStatus', {}, data => {
            this.builderReady = data.installed;
            this.el('omnichar_builder_state').textContent = data.installed ? `ready (omnichar-sdk ${data.version})` : 'not installed';
            this.el('omnichar_builder_install').style.display = data.installed ? 'none' : '';
        }, 0, () => {});
    }

    installBuilder() {
        this.el('omnichar_builder_state').textContent = 'installing...';
        this.el('omnichar_builder_install').style.display = 'none';
        genericRequest('OmnicharInstallBuilder', {}, () => this.checkBuilder(), 0, e => {
            showError(e);
            this.checkBuilder();
        });
    }

    addFiles(role, input) {
        for (let file of input.files) {
            if (this.files[role].length >= OmnicharCreator.MAX_PER_ROLE) {
                showError(`Up to ${OmnicharCreator.MAX_PER_ROLE} references per role.`);
                break;
            }
            if (!OmnicharCreator.TYPES.includes(file.type)) {
                showError(`${file.name}: use a PNG, JPEG or WebP image.`);
                continue;
            }
            if (file.size > OmnicharCreator.MAX_BYTES) {
                showError(`${file.name} is larger than 12 MB.`);
                continue;
            }
            this.files[role].push({ file: file, url: URL.createObjectURL(file) });
        }
        input.value = '';
        this.renderThumbs(role);
    }

    renderThumbs(role) {
        let box = this.el(`omnichar_thumbs_${role}`);
        box.replaceChildren();
        this.files[role].forEach((entry, index) => {
            let thumb = this.make('div', null, 'omnichar-thumb');
            let img = this.make('img');
            img.src = entry.url;
            img.alt = entry.file.name;
            let remove = this.make('button', null, 'omnichar-thumb-remove');
            remove.title = 'Remove';
            remove.setAttribute('aria-label', `Remove ${entry.file.name}`);
            remove.append(this.closeIcon());
            remove.onclick = () => {
                URL.revokeObjectURL(entry.url);
                this.files[role].splice(index, 1);
                this.renderThumbs(role);
            };
            thumb.append(img, remove);
            box.append(thumb);
        });
    }

    closeIcon() {
        let ns = 'http://www.w3.org/2000/svg';
        let svg = document.createElementNS(ns, 'svg');
        for (let [k, v] of Object.entries({ viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', 'stroke-width': '2', 'stroke-linecap': 'round', width: '14', height: '14' })) {
            svg.setAttribute(k, v);
        }
        let path = document.createElementNS(ns, 'path');
        path.setAttribute('d', 'M18 6 6 18M6 6l12 12');
        svg.append(path);
        return svg;
    }

    readAsDataUrl(file) {
        return new Promise((resolve, reject) => {
            let reader = new FileReader();
            reader.onload = () => resolve(reader.result);
            reader.onerror = () => reject(reader.error);
            reader.readAsDataURL(file);
        });
    }

    setStatus(text) {
        this.el('omnichar_char_status').textContent = text;
    }

    async create() {
        if (this.busy) {
            return;
        }
        let name = this.el('omnichar_char_name').value.trim();
        if (!name) {
            showError('Name the character first.');
            return;
        }
        let entries = ['face', 'body', 'cloth'].flatMap(role => this.files[role].map(entry => ({ role: role, file: entry.file })));
        if (entries.length == 0) {
            showError('Add at least one reference image. A face reference gives the best identity.');
            return;
        }
        if (!this.builderReady) {
            showError('Install the character builder first.');
            return;
        }
        this.busy = true;
        this.el('omnichar_char_create').disabled = true;
        this.setStatus('Building...');
        let images;
        try {
            images = await Promise.all(entries.map(async e => ({ role: e.role, data: await this.readAsDataUrl(e.file) })));
        }
        catch (e) {
            this.finish(`Could not read an image: ${e}`);
            return;
        }
        let input = {
            name: name,
            description: this.el('omnichar_char_description').value,
            resolution: parseInt(this.el('omnichar_char_resolution').value),
            overwrite: this.el('omnichar_char_overwrite').checked,
            images: JSON.stringify(images),
        };
        genericRequest('OmnicharCreateCharacter', input, data => {
            this.finish(`Saved ${data.file} with ${data.references} reference${data.references == 1 ? '' : 's'}.`);
            for (let role of Object.keys(this.files)) {
                this.files[role].forEach(entry => URL.revokeObjectURL(entry.url));
                this.files[role] = [];
                this.renderThumbs(role);
            }
            // The Character dropdown only lists a new file after Swarm reloads parameter values.
            refreshParameterValues(true, null, () => this.refreshList());
        }, 0, e => {
            this.finish('');
            showError(e);
        });
    }

    finish(status) {
        this.busy = false;
        this.el('omnichar_char_create').disabled = false;
        this.setStatus(status);
    }

    refreshList() {
        genericRequest('OmnicharListCharacters', {}, data => {
            let box = this.el('omnichar_char_list');
            box.replaceChildren();
            if (data.characters.length == 0) {
                box.append(this.make('div', 'No characters yet. Create one above, or drop .char files into Models/characters.', 'omnichar-hint'));
            }
            for (let file of data.characters) {
                let row = this.make('div', null, 'omnichar-row omnichar-char-row');
                let use = this.make('button', 'Use on Generate tab', 'basic-button');
                use.onclick = () => this.useCharacter(file);
                row.append(this.make('span', file), use);
                box.append(row);
            }
        }, 0, () => {});
    }

    useCharacter(file) {
        let toggle = this.el('input_group_content_omnicharcharacter_toggle');
        if (toggle && !toggle.checked) {
            toggle.click();
        }
        let select = this.el('input_omnicharcharacter');
        if (select) {
            select.value = file;
            select.dispatchEvent(new Event('change'));
        }
        this.el('text2imagetabbutton').click();
    }
}

let omnicharCreator = new OmnicharCreator();
