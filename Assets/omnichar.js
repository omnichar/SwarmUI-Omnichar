// Omnichar for SwarmUI: install button for the node pack, the Omnichar Characters tab and the Omnichar Trainer tab.

addInstallButton('omnicharcharacter', 'omnichar', 'omnichar', 'Install Omnichar Characters');

class OmnicharTrainer {
    // Recommended base first, mirroring Omnichar Studio's Trainer.
    static ARCHS = {
        'z-image': { label: 'Z-Image', bases: [['deturbo', 'Z-Image De-Turbo'], ['turbo_adapter', 'Z-Image Turbo (+ training adapter)']] },
        'flux2': { label: 'FLUX.2 klein', bases: [['raw', 'FLUX.2 klein Base 4B (recommended)'], ['raw_9b', 'FLUX.2 klein Base 9B (needs ~22GB)']] },
        'krea2': { label: 'Krea 2', bases: [['raw', 'Krea 2 RAW (recommended)'], ['turbo_adapter', 'Krea 2 Turbo (+ training adapter)']] },
    };

    constructor() {
        this.state = 'unknown';
        this.datasetId = null;
        this.showLog = false;
        this.wasTraining = false;
        this.modelsReady = false;
        this.downloading = false;
        setInterval(() => this.tick(), 4000);
    }

    el(id) {
        return document.getElementById(id);
    }

    visible() {
        let pane = this.el('omnichartrainer');
        return pane && pane.classList.contains('active');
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

    call(channel, args, callback) {
        genericRequest('OmnicharTrainerCall', { channel: channel, args: JSON.stringify(args) }, data => callback(data.value));
    }

    tick() {
        if (!this.visible()) {
            return;
        }
        genericRequest('OmnicharTrainerStatus', { include_log: this.showLog }, data => this.applyStatus(data), 0, () => {});
        if (this.state == 'running') {
            this.refreshRuns();
            if (this.downloading) {
                this.checkModels();
            }
        }
    }

    applyStatus(data) {
        let first = this.state != 'running' && data.state == 'running';
        this.state = data.state;
        let labels = { not_installed: 'not installed', installing: 'installing (this takes a while)', stopped: 'stopped', starting: 'starting', running: 'running', failed: 'failed, see log' };
        this.el('omnichar_state').textContent = labels[data.state] || data.state;
        this.el('omnichar_install_button').style.display = ['not_installed', 'failed', 'stopped'].includes(data.state) ? '' : 'none';
        this.el('omnichar_install_button').textContent = data.state == 'not_installed' ? 'Install trainer' : 'Reinstall / update';
        this.el('omnichar_start_button').style.display = ['stopped', 'failed'].includes(data.state) ? '' : 'none';
        this.el('omnichar_stop_button').style.display = data.state == 'running' ? '' : 'none';
        for (let card of document.querySelectorAll('.omnichar-needs-running')) {
            card.style.display = data.state == 'running' ? '' : 'none';
        }
        if (data.log) {
            this.el('omnichar_log').textContent = data.log.join('\n');
        }
        if (first) {
            this.populateArchs();
            this.refreshDatasets();
            this.refreshRuns();
        }
    }

    toggleLog() {
        this.showLog = !this.showLog;
        this.el('omnichar_log').style.display = this.showLog ? '' : 'none';
        this.tick();
    }

    install() {
        genericRequest('OmnicharTrainerInstall', {}, () => this.tick());
    }

    start() {
        genericRequest('OmnicharTrainerStart', {}, () => this.tick());
    }

    stop() {
        genericRequest('OmnicharTrainerStop', {}, () => this.tick());
    }

    refreshDatasets(selectId = null) {
        this.call('training:listDatasets', [], datasets => {
            let select = this.el('omnichar_dataset');
            select.replaceChildren();
            for (let dataset of datasets) {
                let option = this.make('option', dataset.triggerWord ? `${dataset.name} (${dataset.triggerWord})` : dataset.name);
                option.value = dataset.id;
                select.append(option);
            }
            this.datasetId = selectId || this.datasetId || (datasets[0] && datasets[0].id) || null;
            if (this.datasetId) {
                select.value = this.datasetId;
            }
            this.refreshItems();
        });
    }

    selectDataset() {
        this.datasetId = this.el('omnichar_dataset').value;
        this.refreshItems();
    }

    createDataset() {
        let name = this.el('omnichar_new_dataset').value.trim();
        if (!name) {
            showError('Name the dataset first.');
            return;
        }
        let input = { name: name, triggerWord: this.el('omnichar_trigger').value.trim() };
        this.call('training:createDataset', [input], dataset => {
            this.el('omnichar_new_dataset').value = '';
            this.refreshDatasets(dataset.id);
        });
    }

    refreshItems() {
        let box = this.el('omnichar_items');
        box.replaceChildren();
        if (!this.datasetId) {
            box.append(this.make('div', 'Create a dataset, then add 10 to 30 images of your subject.', 'omnichar-hint'));
            return;
        }
        this.call('training:listItems', [this.datasetId], items => {
            box.append(this.make('div', `${items.length} image${items.length == 1 ? '' : 's'}`, 'omnichar-hint'));
            for (let item of items) {
                let row = this.make('div', null, 'omnichar-item');
                let caption = this.make('textarea');
                caption.value = item.caption || '';
                caption.placeholder = 'Caption';
                caption.onchange = () => this.call('training:setCaption', [item.id, caption.value], () => {});
                let remove = this.make('button', 'Remove', 'basic-button');
                remove.onclick = () => this.call('training:removeItem', [item.id], () => this.refreshItems());
                row.append(caption, remove);
                box.append(row);
            }
        });
    }

    uploadFiles() {
        let files = [...this.el('omnichar_files').files];
        if (!this.datasetId || files.length == 0) {
            showError('Pick a dataset and some images first.');
            return;
        }
        let next = () => {
            let file = files.shift();
            if (!file) {
                this.el('omnichar_files').value = '';
                this.refreshItems();
                return;
            }
            let reader = new FileReader();
            reader.onload = () => genericRequest('OmnicharTrainerUpload', { dataset_id: this.datasetId, file_name: file.name, data: reader.result }, next, 0, e => { showError(`${file.name}: ${e}`); next(); });
            reader.readAsDataURL(file);
        };
        next();
    }

    autoCaption() {
        if (!this.datasetId) {
            return;
        }
        let style = this.el('omnichar_caption_style').value;
        this.el('omnichar_items').prepend(this.make('div', 'Captioning... the first run downloads the caption model.', 'omnichar-hint'));
        this.call('training:autoCaption', [this.datasetId, false, null, style], () => this.refreshItems());
    }

    populateArchs() {
        let select = this.el('omnichar_arch');
        select.replaceChildren();
        for (let [id, arch] of Object.entries(OmnicharTrainer.ARCHS)) {
            let option = this.make('option', arch.label);
            option.value = id;
            select.append(option);
        }
        this.archChanged();
        for (let id of ['omnichar_steps', 'omnichar_save_every', 'omnichar_resolution']) {
            this.el(id).onchange = () => this.showResolved();
        }
    }

    archChanged() {
        let arch = OmnicharTrainer.ARCHS[this.el('omnichar_arch').value];
        if (!arch) {
            return;
        }
        let select = this.el('omnichar_base');
        select.replaceChildren();
        for (let [value, label] of arch.bases) {
            let option = this.make('option', label);
            option.value = value;
            select.append(option);
        }
        this.showResolved();
        this.checkModels();
    }

    // The trainer needs base weights of its own; Core lists them and fetches them from a fixed list.
    modelParams() {
        return { hyperparams: { arch: this.el('omnichar_arch').value, baseMode: this.el('omnichar_base').value } };
    }

    checkModels() {
        this.call('models:requirements', ['train/lora', this.modelParams()], req => {
            let missing = (req.components || []).filter(c => !c.present && !c.optional);
            this.modelsReady = req.allPresent || missing.length == 0;
            let label = this.el('omnichar_models');
            if (this.modelsReady) {
                this.downloading = false;
                label.textContent = 'Base model ready.';
            }
            else {
                let names = missing.map(c => c.label || c.id).join(', ');
                label.textContent = this.downloading ? `Downloading: ${names}...` : `Needs: ${names}.`;
            }
            this.el('omnichar_download_button').style.display = this.modelsReady || this.downloading ? 'none' : '';
        });
    }

    downloadModels() {
        this.downloading = true;
        this.call('models:download', ['train/lora', 'all', this.modelParams()], () => this.checkModels());
    }

    hyperparams() {
        let rank = parseInt(this.el('omnichar_rank').value);
        return {
            arch: this.el('omnichar_arch').value, baseMode: this.el('omnichar_base').value, baseQuant: 'auto', offload: 'auto',
            rank: rank, alpha: rank, learningRate: parseFloat(this.el('omnichar_lr').value),
            steps: parseInt(this.el('omnichar_steps').value), batchSize: 1, resolution: parseInt(this.el('omnichar_resolution').value),
            saveEvery: parseInt(this.el('omnichar_save_every').value), saveSnapshots: true, gpuIds: [],
            outputName: this.el('omnichar_output').value.trim(), loraScope: 'full', captionDropout: 0.05, flipAugment: false,
        };
    }

    showResolved() {
        let hp = this.hyperparams();
        let checkpoints = Math.floor(hp.steps / Math.max(1, hp.saveEvery));
        this.el('omnichar_resolved').textContent = `Trains at ${hp.resolution}px for ${hp.steps} steps, keeping ${checkpoints} checkpoint${checkpoints == 1 ? '' : 's'} you can export.`;
    }

    startRun() {
        if (!this.datasetId) {
            showError('Pick a dataset first.');
            return;
        }
        if (!this.modelsReady) {
            showError('Download the base model for this run first.');
            return;
        }
        this.call('training:start', [this.datasetId, this.hyperparams()], () => this.refreshRuns());
    }

    refreshRuns() {
        this.call('training:listRuns', [], runs => {
            let box = this.el('omnichar_runs');
            box.replaceChildren();
            let training = runs.some(r => r.status == 'training' || r.status == 'queued');
            if (this.wasTraining && !training) {
                // A finished LoRA only shows in Swarm's picker after a model refresh.
                genericRequest('TriggerRefresh', { strong: true }, () => {}, 0, () => {});
            }
            this.wasTraining = training;
            if (runs.length == 0) {
                box.append(this.make('div', 'No runs yet.', 'omnichar-hint'));
            }
            for (let run of runs) {
                box.append(this.runRow(run));
            }
        });
    }

    runRow(run) {
        let row = this.make('div', null, 'omnichar-run');
        let progress = run.totalSteps ? ` ${run.step} / ${run.totalSteps} steps` : '';
        row.append(this.make('b', run.name), this.make('span', ` ${run.status}${progress}`));
        let bar = this.make('div', null, 'omnichar-bar');
        let fill = this.make('div', null, 'omnichar-bar-fill');
        fill.style.width = `${Math.round((run.progressFraction || 0) * 100)}%`;
        bar.append(fill);
        row.append(bar);
        if (run.error) {
            row.append(this.make('div', run.error, 'omnichar-error'));
        }
        if (run.outputLoraPath) {
            row.append(this.make('div', `LoRA: Omnichar/${run.outputLoraPath.split(/[\\/]/).pop()}`, 'omnichar-hint'));
        }
        let actions = this.make('div', null, 'omnichar-row');
        let button = (label, onclick) => {
            let b = this.make('button', label, 'basic-button');
            b.onclick = onclick;
            actions.append(b);
        };
        if (run.status == 'training' || run.status == 'queued') {
            button('Cancel', () => this.call('training:cancel', [run.id], () => this.refreshRuns()));
        }
        if (run.status == 'interrupted' || run.status == 'failed') {
            button('Resume', () => this.call('training:resume', [run.id], () => this.refreshRuns()));
        }
        button('Checkpoints', () => this.showSnapshots(run, row));
        row.append(actions);
        return row;
    }

    showSnapshots(run, row) {
        this.call('training:snapshots', [run.id], snapshots => {
            let list = this.make('div', null, 'omnichar-snapshots');
            if (snapshots.length == 0) {
                list.append(this.make('div', 'No checkpoints yet.', 'omnichar-hint'));
            }
            for (let snap of snapshots) {
                let b = this.make('button', snap.loraPath ? `Step ${snap.step} (exported)` : `Export step ${snap.step}`, 'basic-button');
                b.onclick = () => this.call('training:exportSnapshot', [run.id, snap.step], () => {
                    b.textContent = `Step ${snap.step} (exported)`;
                    genericRequest('TriggerRefresh', { strong: true }, () => {}, 0, () => {});
                });
                list.append(b);
            }
            row.append(list);
        });
    }
}

let omnicharTrainer = new OmnicharTrainer();

class OmnicharCreator {
    static MAX_PER_ROLE = 3;
    static MAX_BYTES = 12 * 1024 * 1024;
    static TYPES = ['image/png', 'image/jpeg', 'image/webp'];

    constructor() {
        this.files = { face: [], body: [], cloth: [] };
        this.busy = false;
        this.listed = false;
        setInterval(() => this.tick(), 2000);
    }

    el(id) {
        return document.getElementById(id);
    }

    make(tag, text, cls) {
        return omnicharTrainer.make(tag, text, cls);
    }

    tick() {
        let pane = this.el('omnicharcharacters');
        let visible = pane && pane.classList.contains('active');
        if (visible && !this.listed) {
            this.refreshList();
        }
        this.listed = visible;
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
