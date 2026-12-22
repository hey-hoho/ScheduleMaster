(function ($) {
    $.fn.Huploadify = function (opts) {
        var itemTemp = '<div id="${fileID}" class="uploadify-queue-item" style="margin:10px 0"><div class="uploadify-progress progress progress-striped active" style="margin-bottom:10px"><div class="uploadify-progress-bar progress-bar progress-bar-success" role="progressbar" aria-valuemin="0" aria-valuemax="100"></div></div><span class="up_filename" style="margin-right:8px">${fileName}</span><span class="uploadbtn label label-info"  style="margin-right:8px;cursor: pointer;">上传</span><span class="delfilebtn label label-darkorange" style="cursor: pointer;">删除</span></div>';
        var defaults = {
            fileTypeExts: '',//Allowed file types, format '*.jpg;*.doc'
            uploader: '',//URL to submit files to
            auto: false,//Whether to upload automatically
            method: 'post',//Request method, get or post
            multi: true,//Whether multiple files can be selected
            formData: null,//Parameters sent to the server, format: {key1:value1,key2:value2}
            fileObjName: 'file',//Parameter name for the file on the server, e.g. $_FILES['file'] in PHP
            fileSizeLimit: 10240,//Maximum file size, in KB
            showUploadedPercent: false,//Whether to show the upload percentage live, e.g. 20%
            showUploadedSize: false,//Whether to show the uploaded size live, e.g. 1M/2M
            buttonText: '选择文件',//Text on the upload button
            removeTimeout: 1500,//Time before the progress bar disappears after upload
            itemTemplate: itemTemp,//Template for the upload queue
            onUploadStart: null,//Action when upload starts
            onUploadSuccess: null,//Action on upload success
            onUploadComplete: null,//Action on upload complete
            onUploadError: null, //Action on upload failure
            onInit: null,//Action on init
            onCancel: null//Callback after a file is removed; receives the file
        }

        var option = $.extend(defaults, opts);

        //Convert a file size from bytes to KB or MB; if the second argument is true, always convert to KB
        var formatFileSize = function (size, byKB) {
            if (size > 1024 * 1024 && !byKB) {
                size = (Math.round(size * 100 / (1024 * 1024)) / 100).toString() + 'MB';
            }
            else {
                size = (Math.round(size * 100 / 1024) / 100).toString() + 'KB';
            }
            return size;
        }
        //Get a file by its index
        var getFile = function (index, files) {
            for (var i = 0; i < files.length; i++) {
                if (files[i].index == index) {
                    return files[i];
                }
            }
            return false;
        }

        //Convert the file type string to an array, original format *.jpg;*.png
        var getFileTypes = function (str) {
            var result = [];
            var arr1 = str.split(";");
            for (var i = 0, len = arr1.length; i < len; i++) {
                result.push(arr1[i].split(".").pop());
            }
            return result;
        }

        this.each(function () {
            var _this = $(this);
            //Add the file button and upload list first
            var instanceNumber = $('.uploadify').length + 1;
            var inputStr = '<input id="select_btn_' + instanceNumber + '" class="selectbtn" style="display:none;" type="file" name="fileselect[]"';
            inputStr += option.multi ? ' multiple' : '';
            inputStr += ' accept="';
            inputStr += getFileTypes(option.fileTypeExts).join(",");
            inputStr += '"/>';
            inputStr += '<a id="file_upload_' + instanceNumber + '-button" href="javascript:void(0)" class="uploadify-button btn btn-info">';
            inputStr += option.buttonText;
            inputStr += '</a>';
            var uploadFileListStr = '<div id="file_upload_' + instanceNumber + '-queue" class="uploadify-queue"></div>';
            _this.append(inputStr + uploadFileListStr);


            //Create the file object
            var fileObj = {
                fileInput: _this.find('.selectbtn'),				//HTML file input
                uploadFileList: _this.find('.uploadify-queue'),
                url: option.uploader,						//AJAX URL
                fileFilter: [],					//Filtered file array
                filter: function (files) {		//Filter for the selected files
                    var arr = [];
                    var typeArray = getFileTypes(option.fileTypeExts);
                    if (typeArray.length > 0) {
                        for (var i = 0, len = files.length; i < len; i++) {
                            var thisFile = files[i];
                            if (parseInt(formatFileSize(thisFile.size, true)) > option.fileSizeLimit) {
                                alert('文件' + thisFile.name + '大小超出限制！');
                                continue;
                            }
                            if ($.inArray(thisFile.name.split('.').pop(), typeArray) >= 0) {
                                arr.push(thisFile);
                            }
                            else {
                                alert('文件' + thisFile.name + '类型不允许！');
                            }
                        }
                    }
                    return arr;
                },
                //After files are selected
                onSelect: function (files) {
                    for (var i = 0, len = files.length; i < len; i++) {
                        var file = files[i];
                        //Fill the variables used in the template
                        var $html = $(option.itemTemplate.replace(/\${fileID}/g, 'fileupload_' + instanceNumber + '_' + file.index).replace(/\${fileName}/g, file.name).replace(/\${fileSize}/g, formatFileSize(file.size)).replace(/\${instanceID}/g, _this.attr('id')));
                        //If uploading automatically, remove the upload button
                        if (option.auto) {
                            $html.find('.uploadbtn').remove();
                        }
                        this.uploadFileList.append($html);

                        //Whether to show the uploaded file size
                        if (option.showUploadedSize) {
                            var num = '<span class="progressnum"><span class="uploadedsize">0KB</span>/<span class="totalsize">${fileSize}</span></span>'.replace(/\${fileSize}/g, formatFileSize(file.size));
                            $html.find('.uploadify-progress').after(num);
                        }

                        //Whether to show the upload percentage	
                        if (option.showUploadedPercent) {
                            var percentText = '<span class="up_percent">0%</span>';
                            $html.find('.uploadify-progress').after(percentText);
                        }
                        //Whether to upload automatically
                        if (option.auto) {
                            this.funUploadFile(file);
                        }
                        else {
                            //If not uploading automatically, bind the upload event
                            $html.find('.uploadbtn').on('click', (function (file) {
                                return function () { fileObj.funUploadFile(file); }
                            })(file));
                        }
                        //Bind the delete event to the delete file button
                        $html.find('.delfilebtn').on('click', (function (file) {
                            return function () { fileObj.funDeleteFile(file.index); }
                        })(file));
                    }
                },
                //File upload progress
                onProgress: function (file, loaded, total) {
                    var eleProgress = _this.find('#fileupload_' + instanceNumber + '_' + file.index + ' .uploadify-progress');
                    var percent = (loaded / total * 100).toFixed(2) + '%';
                    if (option.showUploadedSize) {
                        eleProgress.nextAll('.progressnum .uploadedsize').text(formatFileSize(loaded));
                        eleProgress.nextAll('.progressnum .totalsize').text(formatFileSize(total));
                    }
                    if (option.showUploadedPercent) {
                        eleProgress.nextAll('.up_percent').text(percent);
                    }
                    eleProgress.children('.uploadify-progress-bar').css('width', percent);
                    if (percent == '100.00%') setTimeout(function () { eleProgress.fadeOut() }, option.removeTimeout);
                },		

                /* Boundary between options and built-in methods */

                //Get the file input
                funGetFiles: function (e) {
                    // Get the file list object
                    var files = e.target.files;
                    //Add more files
                    files = this.filter(files);
                    for (var i = 0, len = files.length; i < len; i++) {
                        this.fileFilter.push(files[i]);
                    }
                    this.funDealFiles(files);
                    return this;
                },

                //Handle selected files and run callbacks
                funDealFiles: function (files) {
                    var fileCount = _this.find('.uploadify-queue .uploadify-queue-item').length;//Number of files already in the queue
                    for (var i = 0, len = files.length; i < len; i++) {
                        files[i].index = ++fileCount;
                        files[i].id = files[i].index;
                    }
                    //Run the select callback
                    this.onSelect(files);

                    return this;
                },

                //Delete the matching file
                funDeleteFile: function (index) {
                    for (var i = 0, len = this.fileFilter.length; i < len; i++) {
                        var file = this.fileFilter[i];
                        if (file.index == index) {
                            this.fileFilter.splice(i, 1);
                            _this.find('#fileupload_' + instanceNumber + '_' + index).fadeOut();
                            option.onCancel && option.onCancel(file);
                            break;
                        }
                    }
                    return this;
                },

                //Upload a file
                funUploadFile: function (file) {
                    var xhr = false;
                    try {
                        xhr = new XMLHttpRequest();//Try to create an XMLHttpRequest object; all browsers except IE support this.
                    } catch (e) {
                        xhr = ActiveXobject("Msxml12.XMLHTTP");//Use a newer IE version to create an IE-compatible object (Msxml2.XMLHTTP).
                    }

                    if (xhr.upload) {
                        // Uploading
                        xhr.upload.addEventListener("progress", function (e) {
                            fileObj.onProgress(file, e.loaded, e.total);
                        }, false);

                        // File upload succeeded or failed
                        xhr.onreadystatechange = function (e) {
                            if (xhr.readyState == 4) {
                                if (xhr.status == 200) {
                                    //Correct the difference between the progress bar and the upload percentage
                                    var thisfile = _this.find('#fileupload_' + instanceNumber + '_' + file.index);
                                    thisfile.find('.uploadify-progress-bar').css('width', '100%');
                                    option.showUploadedSize && thisfile.find('.uploadedsize').text(thisfile.find('.totalsize').text());
                                    option.showUploadedPercent && thisfile.find('.up_percent').text('100%');

                                    option.onUploadSuccess && option.onUploadSuccess(file, xhr.responseText);
                                    //Remove the progress bar after the given delay
                                    //setTimeout(function(){
                                    //                         _this.find('#fileupload_' + instanceNumber + '_' + file.index + ' .uploadify-progress').fadeOut();
                                    //},option.removeTimeout);
                                } else {
                                    option.onUploadError && option.onUploadError(file, xhr.responseText);
                                }
                                option.onUploadComplete && option.onUploadComplete(file, xhr.responseText);
                                //Clear the existing value in the file input
                                fileObj.fileInput.val('');
                            }
                        };

                        option.onUploadStart && option.onUploadStart();
                        // Start uploading
                        xhr.open(option.method, this.url, true);
                        xhr.setRequestHeader("X-Requested-With", "XMLHttpRequest");
                        var fd = new FormData();
                        fd.append(option.fileObjName, file);
                        if (option.formData) {
                            for (key in option.formData) {
                                fd.append(key, option.formData[key]);
                            }
                        }

                        xhr.send(fd);
                    }
                },

                init: function () {
                    //File input selection
                    if (this.fileInput.length > 0) {
                        this.fileInput.change(function (e) {
                            fileObj.funGetFiles(e);
                        });
                    }

                    //Trigger the file input click when the upload button is clicked
                    _this.find('.uploadify-button').on('click', function () {
                        _this.find('.selectbtn').trigger('click');
                    });

                    option.onInit && option.onInit();
                }
            };

            //Initialize the file object
            fileObj.init();
        });
    }

})(jQuery)