import SwiftUI

struct SettingsView: View {
    @ObservedObject var settings = AppSettings.shared
    let onClear: () -> Void
    let onRequestAccessibility: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header

            Divider()

            VStack(alignment: .leading, spacing: 18) {
                section("История") {
                    row("Хранить историю") {
                        Picker("", selection: $settings.retention) {
                            ForEach(Retention.allCases) { Text($0.title).tag($0) }
                        }
                        .labelsHidden()
                        .frame(width: 130)
                    }

                    row("Максимум элементов") {
                        HStack(spacing: 8) {
                            Text("\(settings.maxItems)")
                                .font(.system(size: 13, weight: .medium))
                                .monospacedDigit()
                                .frame(minWidth: 36, alignment: .trailing)
                            Stepper("", value: $settings.maxItems, in: 20...2000, step: 20)
                                .labelsHidden()
                        }
                    }
                }

                section("Основное") {
                    row("Запускать при входе") {
                        Toggle("", isOn: $settings.launchAtLogin)
                            .labelsHidden()
                            .toggleStyle(.switch)
                    }

                    row("Горячая клавиша") {
                        Text("⌘⇧V")
                            .font(.system(size: 13, weight: .medium, design: .rounded))
                            .foregroundStyle(.secondary)
                    }

                    row("Автоматическая вставка") {
                        Button("Разрешить…", action: onRequestAccessibility)
                            .controlSize(.small)
                    }
                }
            }
            .padding(20)

            Divider()

            HStack {
                Button(role: .destructive, action: onClear) {
                    Label("Очистить историю", systemImage: "trash")
                }
                Spacer()
                Text("Paste 1.0")
                    .font(.system(size: 11))
                    .foregroundStyle(.tertiary)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 14)
        }
        .frame(width: 440)
        .fixedSize(horizontal: false, vertical: true)
    }

    // MARK: - Pieces

    private var header: some View {
        HStack(spacing: 12) {
            if let icon = NSApp.applicationIconImage {
                Image(nsImage: icon)
                    .resizable()
                    .frame(width: 44, height: 44)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text("Paste")
                    .font(.system(size: 16, weight: .semibold))
                Text("Менеджер буфера обмена")
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
            }
            Spacer()
        }
        .padding(20)
    }

    private func section<Content: View>(_ title: String,
                                        @ViewBuilder _ content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(title.uppercased())
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(.secondary)
            content()
        }
    }

    private func row<Trailing: View>(_ label: String,
                                     @ViewBuilder _ trailing: () -> Trailing) -> some View {
        HStack {
            Text(label)
                .font(.system(size: 13))
            Spacer(minLength: 16)
            trailing()
        }
    }
}
