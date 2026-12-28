import 'package:material_ui/material_ui.dart';

import '../network/api_client.dart';
import 'common.dart';

/// One input in an [ApiForm]. [name] matches the API's field name so server errors land on it.
class FieldSpec {
  const FieldSpec(
    this.name,
    this.label, {
    this.initial = '',
    this.required = false,
    this.lines = 1,
    this.keyboard,
    this.obscure = false,
    this.choices,
    this.hint,
    this.autofill,
  });

  final String name;
  final String label;
  final String initial;
  final bool required;
  final int lines;
  final TextInputType? keyboard;
  final bool obscure;

  /// Renders a dropdown of value to label.
  final Map<String, String>? choices;
  final String? hint;
  final String? autofill;
}

/// A button inside a form that fills fields, such as with the device position.
class FormFill {
  const FormFill(this.label, this.icon, this.run);

  final String label;
  final IconData icon;
  final Future<Map<String, String>> Function() run;
}

/// Validated form that submits to the API and shows the server's field errors.
class ApiForm extends StatefulWidget {
  const ApiForm({super.key, required this.fields, required this.submitLabel, required this.onSubmit, this.fills = const []});

  final List<FieldSpec> fields;
  final List<FormFill> fills;
  final String submitLabel;
  final Future<void> Function(Map<String, String> values) onSubmit;

  @override
  State<ApiForm> createState() => _ApiFormState();
}

class _ApiFormState extends State<ApiForm> {
  final _form = GlobalKey<FormState>();
  late final Map<String, TextEditingController> _controllers = {
    for (final f in widget.fields) f.name: TextEditingController(text: f.initial),
  };
  Map<String, String> _serverErrors = const {};
  String? _error;
  bool _busy = false;

  @override
  void dispose() {
    for (final c in _controllers.values) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    setState(() {
      _serverErrors = const {};
      _error = null;
    });
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await widget.onSubmit({for (final e in _controllers.entries) e.key: e.value.text});
    } on ApiException catch (error) {
      if (!mounted) return;
      final known = widget.fields.map((f) => f.name).toSet();
      final other = error.fields.entries.where((e) => !known.contains(e.key)).map((e) => e.value);
      setState(() {
        _serverErrors = error.fields;
        _error = error.fields.isEmpty ? error.message : (other.isEmpty ? null : other.join('\n'));
      });
    } catch (error) {
      if (mounted) setState(() => _error = errorText(error));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _fill(FormFill fill) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final values = await fill.run();
      for (final entry in values.entries) {
        _controllers[entry.key]?.text = entry.value;
      }
    } catch (error) {
      if (mounted) setState(() => _error = errorText(error));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Form(
      key: _form,
      child: AutofillGroup(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          mainAxisSize: MainAxisSize.min,
          children: [
            for (final field in widget.fields) Padding(padding: const EdgeInsets.only(bottom: 12), child: _input(field)),
            for (final fill in widget.fills)
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: OutlinedButton.icon(onPressed: _busy ? null : () => _fill(fill), icon: Icon(fill.icon, size: 18), label: Text(fill.label)),
              ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: Semantics(
                  liveRegion: true,
                  child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error)),
                ),
              ),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: _busy
                  ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                  : Text(widget.submitLabel),
            ),
          ],
        ),
      ),
    );
  }

  Widget _input(FieldSpec field) {
    final controller = _controllers[field.name]!;
    final decoration = InputDecoration(labelText: field.label, hintText: field.hint, errorText: _serverErrors[field.name], errorMaxLines: 3);
    String? validate(String? value) => field.required && (value ?? '').trim().isEmpty ? '${field.label} is required' : null;
    if (field.choices != null) {
      return DropdownButtonFormField<String>(
        initialValue: field.choices!.containsKey(controller.text) ? controller.text : null,
        decoration: decoration,
        isExpanded: true,
        items: [for (final c in field.choices!.entries) DropdownMenuItem(value: c.key, child: Text(c.value))],
        onChanged: (value) => controller.text = value ?? '',
        validator: validate,
      );
    }
    return TextFormField(
      controller: controller,
      decoration: decoration,
      obscureText: field.obscure,
      keyboardType: field.keyboard ?? (field.lines > 1 ? TextInputType.multiline : null),
      autofillHints: field.autofill == null ? null : [field.autofill!],
      minLines: field.lines,
      maxLines: field.lines,
      textInputAction: field.lines > 1 ? TextInputAction.newline : TextInputAction.next,
      validator: validate,
      onFieldSubmitted: field.lines > 1 || field != widget.fields.last ? null : (_) => _submit(),
    );
  }
}

/// Shows an [ApiForm] in a dialog; closes once the request succeeds. Returns true if it did.
Future<bool> showFormDialog(
  BuildContext context, {
  required String title,
  required List<FieldSpec> fields,
  required String submitLabel,
  required Future<void> Function(Map<String, String> values) onSubmit,
  List<FormFill> fills = const [],
  String? success,
}) async {
  final done = await showDialog<bool>(
    context: context,
    builder: (dialog) => AlertDialog(
      title: Text(title),
      content: SizedBox(
        width: 480,
        child: SingleChildScrollView(
          child: Padding(
            padding: const EdgeInsets.only(top: 8),
            child: ApiForm(
              fields: fields,
              fills: fills,
              submitLabel: submitLabel,
              onSubmit: (values) async {
                await onSubmit(values);
                if (dialog.mounted) Navigator.of(dialog).pop(true);
              },
            ),
          ),
        ),
      ),
      actions: [TextButton(onPressed: () => Navigator.of(dialog).pop(false), child: const Text('Cancel'))],
    ),
  );
  if (done == true && success != null && context.mounted) { showMessage(context, success); }
  return done == true;
}
