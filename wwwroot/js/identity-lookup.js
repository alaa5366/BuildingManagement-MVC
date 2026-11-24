(() => {
    if (window.__identityLookupInitialized) return;
    window.__identityLookupInitialized = true;

    const minLength = 2;
    const rootOf = element => element.closest("[data-identity-lookup]");
    const parts = root => ({
        value: root.querySelector("[data-identity-lookup-value]"),
        search: root.querySelector("[data-identity-lookup-search]"),
        role: root.querySelector("[data-identity-lookup-role]"),
        results: root.querySelector("[data-identity-lookup-results]"),
        status: root.querySelector("[data-identity-lookup-status]")
    });

    const initialize = root => {
        if (!root || root.dataset.lookupInitialized) return;
        root.dataset.lookupInitialized = "true";
        const { value, search } = parts(root);
        if (value.value) {
            search.required = false;
            search.placeholder = "جارٍ تحميل الاختيار الحالي...";
            request(root, value.value, 1, false, true);
        }
    };

    const request = async (root, query, page = 1, append = false, resolving = false) => {
        const p = parts(root);
        if (!query || query.trim().length < minLength) {
            p.results.hidden = true;
            p.status.textContent = "اكتب حرفين على الأقل لبدء البحث.";
            return;
        }
        if (root._lookupAbort) root._lookupAbort.abort();
        const abort = new AbortController();
        root._lookupAbort = abort;
        const params = new URLSearchParams({
            q: query.trim(),
            entity: root.dataset.entity || "account",
            purpose: root.dataset.purpose || "any",
            role: p.role?.value || root.dataset.roleFilter || "all",
            page: String(page),
            pageSize: "20"
        });
        if (root.dataset.contextId) params.set("contextId", root.dataset.contextId);
        p.status.textContent = "جارٍ البحث...";
        try {
            const response = await fetch((root.dataset.searchUrl || "/AccountLookup/Search") + "?" + params.toString(), {
                credentials: "same-origin",
                headers: { "Accept": "application/json" },
                signal: abort.signal
            });
            if (!response.ok) throw new Error("lookup");
            const payload = await response.json();
            if (abort.signal.aborted) return;
            if (append) p.results.querySelector("[data-lookup-more]")?.remove();
            else p.results.replaceChildren();
            const items = payload.items || [];
            if (resolving) {
                const selected = items.find(item => String(item.id).toLowerCase() === String(p.value.value).toLowerCase());
                if (selected) {
                    p.search.value = selected.label + (selected.detail ? " — " + selected.detail : "");
                    p.search.required = false;
                    root.dispatchEvent(new CustomEvent("identitylookup:selected", {
                        bubbles: true,
                        detail: {
                            id: selected.id,
                            label: selected.label || "",
                            phone: selected.phone || "",
                            whatsapp: selected.whatsapp || "",
                            email: selected.email || ""
                        }
                    }));
                } else {
                    p.value.value = "";
                    p.search.required = root.dataset.required === "true";
                }
                p.search.placeholder = root.dataset.placeholder || "ابحث بالاسم أو الهاتف أو البريد الإلكتروني...";
                p.results.hidden = true;
                p.status.textContent = selected ? "تم تحميل الاختيار الحالي." : "أعد البحث لاختيار حساب.";
                return;
            }
            items.forEach(item => {
                const button = document.createElement("button");
                button.type = "button";
                button.className = "list-group-item list-group-item-action text-start";
                button.setAttribute("role", "option");
                button.dataset.lookupId = item.id;
                button.dataset.lookupLabel = item.label || "";
                button.dataset.lookupPhone = item.phone || "";
                button.dataset.lookupWhatsapp = item.whatsapp || "";
                button.dataset.lookupEmail = item.email || "";
                const title = document.createElement("strong");
                title.textContent = item.label || "";
                const detail = document.createElement("small");
                detail.className = "d-block text-muted";
                detail.textContent = [item.detail, (item.roles || []).join(" · "), item.status].filter(Boolean).join(" · ");
                button.append(title, detail);
                p.results.append(button);
            });
            if (payload.hasMore) {
                const more = document.createElement("button");
                more.type = "button";
                more.className = "list-group-item list-group-item-action text-center";
                more.textContent = "تحميل المزيد";
                more.dataset.lookupMore = String(page + 1);
                p.results.append(more);
            }
            p.results.hidden = false;
            p.status.textContent = items.length ? "اختر الحساب الصحيح من النتائج." : "لا توجد نتائج مطابقة.";
            if (!items.length && !append) p.results.hidden = true;
        } catch (error) {
            if (error.name !== "AbortError") {
                p.results.hidden = true;
                p.status.textContent = "تعذر تحميل النتائج. حاول مرة أخرى.";
            }
        }
    };

    document.querySelectorAll("[data-identity-lookup]").forEach(initialize);
    document.addEventListener("focusin", event => {
        const root = rootOf(event.target);
        if (root) initialize(root);
    });
    document.addEventListener("input", event => {
        if (!event.target.matches("[data-identity-lookup-search]")) return;
        const root = rootOf(event.target);
        const p = parts(root);
        p.value.value = "";
        p.search.required = root.dataset.required === "true";
        clearTimeout(root._lookupDebounce);
        root._lookupAbort?.abort();
        root._lookupAbort = null;
        const query = event.target.value;
        if (query.trim().length < minLength) {
            p.results.hidden = true;
            p.status.textContent = "اكتب حرفين على الأقل لبدء البحث.";
            return;
        }
        root._lookupDebounce = setTimeout(() => request(root, query), 250);
    });
    document.addEventListener("change", event => {
        if (!event.target.matches("[data-identity-lookup-role]")) return;
        const root = rootOf(event.target);
        const p = parts(root);
        p.value.value = "";
        p.search.required = root.dataset.required === "true";
        if (p.search.value.trim().length >= minLength) request(root, p.search.value);
    });
    document.addEventListener("click", event => {
        const result = event.target.closest("[data-lookup-id]");
        if (result) {
            const root = rootOf(result);
            const p = parts(root);
            clearTimeout(root._lookupDebounce);
            root._lookupAbort?.abort();
            root._lookupAbort = null;
            p.value.value = result.dataset.lookupId;
            p.search.value = result.dataset.lookupLabel;
            p.search.required = false;
            p.results.hidden = true;
            p.status.textContent = "تم اختيار الحساب.";
            p.search.setCustomValidity("");
            root.dispatchEvent(new CustomEvent("identitylookup:selected", {
                bubbles: true,
                detail: {
                    id: result.dataset.lookupId,
                    label: result.dataset.lookupLabel,
                    phone: result.dataset.lookupPhone,
                    whatsapp: result.dataset.lookupWhatsapp,
                    email: result.dataset.lookupEmail
                }
            }));
            return;
        }
        const more = event.target.closest("[data-lookup-more]");
        if (more) {
            const root = rootOf(more);
            const p = parts(root);
            request(root, p.search.value, Number(more.dataset.lookupMore), true);
            return;
        }
        const clear = event.target.closest("[data-identity-lookup-clear]");
        if (clear) {
            const root = rootOf(clear);
            const p = parts(root);
            clearTimeout(root._lookupDebounce);
            root._lookupAbort?.abort();
            root._lookupAbort = null;
            p.value.value = "";
            p.search.value = "";
            p.search.required = root.dataset.required === "true";
            p.results.hidden = true;
            p.status.textContent = "تم مسح الاختيار.";
            root.dispatchEvent(new CustomEvent("identitylookup:cleared", { bubbles: true }));
            p.search.focus();
        }
    });
    document.addEventListener("submit", event => {
        const invalid = [...event.target.querySelectorAll("[data-identity-lookup][data-required='true']")]
            .find(root => !parts(root).value.value);
        if (invalid) {
            event.preventDefault();
            const p = parts(invalid);
            p.search.setCustomValidity("اختر عنصرًا من نتائج البحث.");
            p.search.reportValidity();
            p.search.focus();
        }
    }, true);
    document.addEventListener("change", event => {
        if (event.target.matches("[data-identity-lookup-search]")) event.target.setCustomValidity("");
    });
})();
