import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'providers.dart';

/// A card with a title, status and its actions.
class Record extends StatelessWidget {
  const Record(this.title, this.subtitle, {super.key, this.status, this.actions = const []});

  final String title;
  final String subtitle;
  final String? status;
  final List<Widget> actions;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 6),
    child: KiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
              ),
              if (status != null) StatusBadge(status!),
            ],
          ),
          Text(subtitle),
          if (actions.isNotEmpty) ...[const SizedBox(height: 8), Wrap(spacing: 8, runSpacing: 8, children: actions)],
        ],
      ),
    ),
  );
}

/// Search box that applies on Enter.
class SearchField extends StatelessWidget {
  const SearchField(this.label, {super.key, required this.initial, required this.onSearch});

  final String label;
  final String initial;
  final ValueChanged<String> onSearch;

  @override
  Widget build(BuildContext context) => TextFormField(
    initialValue: initial,
    textInputAction: TextInputAction.search,
    decoration: InputDecoration(labelText: label, prefixIcon: const Icon(Icons.search)),
    onFieldSubmitted: (v) => onSearch(v.trim()),
  );
}

/// A row of single-choice filter chips.
class Choices<T> extends StatelessWidget {
  const Choices(this.options, {super.key, required this.selected, required this.onSelected});

  final List<(T, String)> options;
  final T selected;
  final ValueChanged<T> onSelected;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 8),
    child: Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (final (value, label) in options)
          ChoiceChip(label: Text(label), selected: selected == value, onSelected: (_) => onSelected(value)),
      ],
    ),
  );
}

/// A one-click action that needs no further input.
Widget adminAction(BuildContext context, WidgetRef ref, String label, String path) => BusyButton(
  label: label,
  tonal: true,
  onPressed: () => attempt(context, () async {
    await ref.read(apiClientProvider).post(path);
    reloadAdmin(ref);
  }, success: '$label: done'),
);

/// An action that records a reason; the dialog is also the confirmation.
Widget reasonAction(BuildContext context, WidgetRef ref, String label, String path, {String? title, VoidCallback? onDone}) =>
    OutlinedButton(
      onPressed: () async {
        final done = await showFormDialog(
          context,
          title: title ?? label,
          submitLabel: 'Confirm',
          success: '$label: done',
          fields: const [FieldSpec('reason', 'Reason', required: true, lines: 2)],
          onSubmit: (v) async {
            await ref.read(apiClientProvider).post(path, v);
            reloadAdmin(ref);
          },
        );
        if (done) onDone?.call();
      },
      child: Text(label),
    );
