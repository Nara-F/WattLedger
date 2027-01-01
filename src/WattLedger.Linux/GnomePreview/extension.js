import Clutter from 'gi://Clutter';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import St from 'gi://St';
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';

// Ubuntu AppIndicators does not display StatusNotifier tooltips. Attach to
// WattLedger's existing actor so the shell owns placement and pointer events.
export default class TrayPreview extends Extension {
    enable() {
        this._waiting = new Set();
        this._boxes = [Main.panel._leftBox, Main.panel._centerBox, Main.panel._rightBox];
        for (const box of this._boxes) {
            box.connectObject('child-added', () => {
                if (this._pending) return;
                this._pending = GLib.idle_add(GLib.PRIORITY_DEFAULT_IDLE, () => {
                    this._pending = 0;
                    this._attach();
                    return GLib.SOURCE_REMOVE;
                });
            }, this);
        }
        this._attach();
    }

    _attach() {
        if (this._icon) return;
        for (const [key, icon] of Object.entries(Main.panel.statusArea)) {
            if (!key.startsWith('appindicator-') || !icon?._indicator) continue;
            // AppIndicators inserts the actor before its async D-Bus properties
            // are necessarily available. Recheck once it becomes visible.
            const id = icon._indicator.id;
            if (!id && !this._waiting.has(icon)) {
                this._waiting.add(icon);
                icon.connectObject('notify::visible', () => {
                    if (!icon.visible) return;
                    icon.disconnectObject(this);
                    this._waiting.delete(icon);
                    this._attach();
                }, 'destroy', () => this._waiting.delete(icon), this);
            }
            if (id !== 'WattLedger' && !id?.startsWith('WattLedger\n')) continue;
            if (this._waiting.delete(icon)) icon.disconnectObject(this);
            this._icon = icon;
            icon.connectObject('notify::hover', () => this._hover(), 'destroy', () => {
                this._hide();
                this._icon = null;
            }, this);
            icon.menu?.connectObject('open-state-changed', () => this._hide(), this);
            this._hover();
            break;
        }
    }

    _hover() {
        this._hide();
        if (!this._icon.hover || this._icon.menu?.isOpen) return;
        this._timer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 300, () => {
            this._timer = 0;
            this._read();
            return GLib.SOURCE_REMOVE;
        });
    }

    _read() {
        // Avalonia publishes ToolTipText as the StatusNotifier Title. Read the
        // current property directly because some hosts cache the original title.
        const request = new Gio.Cancellable();
        this._request = request;
        Gio.DBus.session.call(this._icon._indicator.busName, '/StatusNotifierItem',
            'org.freedesktop.DBus.Properties', 'Get',
            new GLib.Variant('(ss)', ['org.kde.StatusNotifierItem', 'Title']),
            new GLib.VariantType('(v)'), Gio.DBusCallFlags.NO_AUTO_START, 1500, request,
            (bus, reply) => {
                if (request.is_cancelled()) return;
                this._request = null;
                let title;
                try {
                    title = bus.call_finish(reply).deepUnpack()[0].deepUnpack();
                } catch {
                    this._hide();
                    return;
                }
                if (!this._icon?.hover || !title.startsWith('WattLedger\n')) {
                    this._hide();
                    return;
                }
                this._show(title);
                this._timer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 2000, () => {
                    this._timer = 0;
                    this._read();
                    return GLib.SOURCE_REMOVE;
                });
            });
    }

    _show(title) {
        const monitor = Main.layoutManager.findMonitorForActor(this._icon);
        if (!monitor) return;
        if (!this._panel) {
            this._panel = new St.BoxLayout({orientation: Clutter.Orientation.VERTICAL, reactive: false,
                style: 'background-color: #22252b; border-radius: 14px; padding: 14px 18px; spacing: 5px;'});
            Main.layoutManager.addTopChrome(this._panel);
        }
        if (this._title === title) return;
        this._title = title;
        this._panel.destroy_all_children();
        for (const [i, text] of title.split('\n').slice(0, 5).entries()) {
            const style = i === 1 ? 'font-size: 19px; font-weight: bold; color: #67e8b6;'
                : 'font-size: 13px; color: #eee;';
            this._panel.add_child(new St.Label({text: text.slice(0, 100), style}));
        }
        const [x, y] = this._icon.get_transformed_position();
        const [w, h] = this._icon.get_transformed_size();
        const [, , width, height] = this._panel.get_preferred_size();
        const left = Math.max(monitor.x + 8, Math.min(x + (w - width) / 2,
            monitor.x + monitor.width - width - 8));
        const top = y < monitor.y + monitor.height / 2 ? y + h + 8 : y - height - 8;
        this._panel.set_position(Math.round(left), Math.round(top));
    }

    _hide() {
        if (this._timer) GLib.Source.remove(this._timer);
        this._timer = 0;
        this._request?.cancel();
        this._request = null;
        this._panel?.destroy();
        this._panel = null;
        this._title = null;
    }

    disable() {
        this._hide();
        if (this._pending) GLib.Source.remove(this._pending);
        this._pending = 0;
        for (const box of this._boxes) box.disconnectObject(this);
        this._boxes = null;
        for (const icon of this._waiting) icon.disconnectObject(this);
        this._waiting.clear();
        this._icon?.menu?.disconnectObject(this);
        this._icon?.disconnectObject(this);
        this._icon = null;
    }
}
