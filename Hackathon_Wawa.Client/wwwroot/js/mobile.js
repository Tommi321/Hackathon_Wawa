(() => {
    let installPrompt;
    const standalone = matchMedia("(display-mode: standalone)");

    window.addEventListener("beforeinstallprompt", event => {
        event.preventDefault();
        installPrompt = event;
        window.dispatchEvent(new Event("tarcza-install-change"));
    });
    window.addEventListener("appinstalled", () => {
        installPrompt = null;
        window.dispatchEvent(new Event("tarcza-install-change"));
    });

    customElements.define("tarcza-install", class extends HTMLElement {
        connectedCallback() {
            const button = this.querySelector("[data-install]");
            const update = () => {
                const installed = standalone.matches || navigator.standalone === true;
                this.querySelector("[data-installed]").hidden = !installed;
                this.querySelector("[data-manual]").hidden = installed || !!installPrompt;
                button.hidden = installed || !installPrompt;
            };
            this.listeners = new AbortController();
            const options = { signal: this.listeners.signal };
            button.addEventListener("click", async () => {
                const prompt = installPrompt;
                if (!prompt) return;
                installPrompt = null;
                update();
                try {
                    await prompt.prompt();
                } catch {
                    update();
                }
            }, options);
            window.addEventListener("tarcza-install-change", update, options);
            standalone.addEventListener("change", update, options);
            update();
        }

        disconnectedCallback() {
            this.listeners?.abort();
        }
    });

    let registration;
    if ("serviceWorker" in navigator) {
        registration = navigator.serviceWorker.register("service-worker.js", { updateViaCache: "none" });
        registration.then(informujOAktualizacji)
            .catch(error => console.warn("Pamięć offline jest niedostępna.", error));
    }

    function informujOAktualizacji(workerRegistration) {
        const panel = document.getElementById("alerto-update");
        const button = panel?.querySelector("button");
        if (!button) return;
        const showUpdate = () => { panel.hidden = !workerRegistration.waiting; };
        let reloading = false;

        button.addEventListener("click", () => {
            if (!workerRegistration.waiting || reloading) return;
            reloading = true;
            button.disabled = true;
            workerRegistration.waiting.postMessage({ type: "ACTIVATE_UPDATE" });
        });
        navigator.serviceWorker.addEventListener("controllerchange", () => {
            if (reloading) location.reload();
            else showUpdate();
        });
        workerRegistration.addEventListener("updatefound", () => {
            workerRegistration.installing?.addEventListener("statechange", showUpdate);
        });
        showUpdate();
    }

    customElements.define("tarcza-offline-status", class extends HTMLElement {
        connectedCallback() {
            this.listeners = new AbortController();
            const update = async () => {
                const status = this.querySelector("[role=status]");
                try {
                    if (!registration) {
                        status.textContent = "Pamięć offline na telefonie wymaga adresu HTTPS.";
                        return;
                    }
                    await registration;
                    status.textContent = await window.corridor.offlineReady()
                        ? "Aplikacja jest gotowa do uruchomienia offline na tym urządzeniu."
                        : "Trwa przygotowanie pamięci offline. W lokalnym trybie programistycznym użyj wersji opublikowanej.";
                } catch {
                    status.textContent = "Nie udało się przygotować pamięci offline. Otwórz aplikację ponownie przy dostępie do internetu.";
                }
            };
            navigator.serviceWorker?.addEventListener("controllerchange", update, { signal: this.listeners.signal });
            update();
        }

        disconnectedCallback() {
            this.listeners?.abort();
        }
    });
})();