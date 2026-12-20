const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { JSDOM } = require("jsdom");

const siteJs = fs.readFileSync(path.join(__dirname, "..", "..", "wwwroot", "js", "site.js"), "utf8");

function setup() {
    const dom = new JSDOM(`<!DOCTYPE html><html><body>
        <select id="navSelect" data-action="navigate">
            <option value="one">One</option>
            <option value="two">Two</option>
        </select>
        <form id="monthForm">
            <input type="month" id="monthInput" data-action="submitForm" />
        </form>
        <form id="confirmForm" data-action="confirm" data-confirm="Sure?">
            <select id="innerSelect"><option value="x">X</option></select>
            <button type="submit" id="confirmButton">Go</button>
        </form>
        <input type="checkbox" id="tenantToggle" data-action="setTenantCheck" />
        <button type="button" id="allButton" data-action="selectAll" data-args='[true]'>All</button>
    </body></html>`, { runScripts: "outside-only", url: "http://localhost/" });

    dom.window.eval(siteJs);

    const calls = [];
    const actions = dom.window.bmActions;
    actions.navigate = (el) => calls.push("navigate:" + el.value);
    actions.submitForm = () => calls.push("submitForm");
    actions.confirm = (el) => calls.push("confirm:" + el.getAttribute("data-confirm"));
    actions.setTenantCheck = (el) => calls.push("setTenantCheck:" + el.checked);
    actions.selectAll = (checked, el) => calls.push("selectAll:" + checked + ":" + el.id);

    return { dom, calls };
}

function click(w, el) {
    el.dispatchEvent(new w.MouseEvent("click", { bubbles: true, cancelable: true }));
}
function change(w, el) {
    el.dispatchEvent(new w.Event("change", { bubbles: true }));
}
function submit(w, el) {
    el.dispatchEvent(new w.Event("submit", { bubbles: true, cancelable: true }));
}

test("select navigates on change but not on click", () => {
    const { dom, calls } = setup();
    const w = dom.window;
    const select = w.document.getElementById("navSelect");

    click(w, select);
    assert.deepEqual(calls, [], "click must not navigate before a value is chosen");

    select.value = "two";
    change(w, select);
    assert.deepEqual(calls, ["navigate:two"]);
});

test("month input submits on change but not on click", () => {
    const { dom, calls } = setup();
    const w = dom.window;
    const input = w.document.getElementById("monthInput");

    click(w, input);
    assert.deepEqual(calls, []);

    change(w, input);
    assert.deepEqual(calls, ["submitForm"]);
});

test("change inside a form-level confirm does not re-run it; submit runs it once", () => {
    const { dom, calls } = setup();
    const w = dom.window;
    const form = w.document.getElementById("confirmForm");

    change(w, w.document.getElementById("innerSelect"));
    assert.deepEqual(calls, [], "change bubbles but must not trigger the form confirm");

    click(w, form);
    assert.deepEqual(calls, [], "clicking the form itself must not confirm");

    submit(w, form);
    assert.deepEqual(calls, ["confirm:Sure?"]);
});

test("data-args are parsed and the triggering element is passed last", () => {
    const { dom, calls } = setup();
    const w = dom.window;

    click(w, w.document.getElementById("allButton"));
    assert.deepEqual(calls, ["selectAll:true:allButton"]);
});

test("checkbox actions run on change", () => {
    const { dom, calls } = setup();
    const w = dom.window;
    const checkbox = w.document.getElementById("tenantToggle");

    checkbox.checked = true;
    change(w, checkbox);
    assert.deepEqual(calls, ["setTenantCheck:true"]);
});
